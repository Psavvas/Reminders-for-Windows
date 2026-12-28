using System.Net;
using ICloud.Shared;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Notes.Core;

public sealed class CloudException(string message, bool invalidQuery = false) : Exception(message)
{
    internal bool InvalidQuery { get; } = invalidQuery;
}

public sealed record Region(bool China)
{
    public string Domain => China ? ICloudHosts.MainlandChina : ICloudHosts.Worldwide;
    public string Origin => $"https://www.{Domain}";
    public string NotesUrl => $"{Origin}/notes/";

    public bool Allows(Uri uri) =>
        ICloudHosts.IsSecure(uri) && ICloudHosts.IsAppleHost(uri.IdnHost, Domain);

    // As in Reminders, a successful private CloudKit read is only a signal to
    // try the handoff. Validate the account and Notes access independently.
    public bool IsNotesRead(string address, int status) =>
        status == 200 && Uri.TryCreate(address, UriKind.Absolute, out var uri) && DatabaseHost(uri) &&
        uri.AbsolutePath is "/database/1/com.apple.notes/production/private/records/query"
            or "/database/1/com.apple.notes/production/private/records/lookup"
            or "/database/1/com.apple.notes/production/private/changes/zone";

    internal bool Database(Uri uri) => DatabaseHost(uri) &&
        uri.AbsolutePath == "/" && uri.Query == "" && uri.Fragment == "";

    private bool DatabaseHost(Uri uri) => Allows(uri) &&
        (uri.IdnHost == "ckdatabasews." + Domain || uri.IdnHost.EndsWith("-ckdatabasews." + Domain, StringComparison.Ordinal));
}

public sealed class ICloudClient : IDisposable
{
    private readonly HttpClient http;
    private readonly Region region;
    private readonly string clientId = Guid.NewGuid().ToString();
    private string database = "";
    private string dsid = "";
    public string AccountKey => (region.China ? "cn-" : "global-") + dsid;
    public string Account { get; private set; } = "";
    public void Dispose() => http.Dispose();

    public ICloudClient(Region region, CookieContainer cookies, string userAgent)
        : this(region, new HttpClientHandler
        {
            CookieContainer = cookies,
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All
        }, userAgent) { }

    internal ICloudClient(Region region, HttpMessageHandler handler, string userAgent)
    {
        this.region = region;
        http = new(handler) { Timeout = TimeSpan.FromSeconds(35), MaxResponseContentBufferSize = 24 * 1024 * 1024 };
        http.DefaultRequestHeaders.Add("Origin", region.Origin);
        http.DefaultRequestHeaders.Referrer = new Uri(region.Origin + "/");
        http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    private string Query => $"?clientBuildNumber=2612Build21&clientMasteringNumber=2612Build21&clientId={clientId}";
    private const string Expired = "Finish signing in on iCloud.com, then try again.";
    private const string Conflict = "This note changed in iCloud. Refresh to compare versions or save your draft as a copy.";

    public async Task ValidateAsync(CancellationToken token)
    {
        var data = await Post($"https://setup.{region.Domain}/setup/ws/1/validate{Query}", null, token);
        var id = data["dsInfo"]?["dsid"]?.ToString();
        if (data["hsaChallengeRequired"]?.GetValue<bool>() == true ||
            string.IsNullOrEmpty(id) || id.Length > 30 || !id.All(char.IsAsciiDigit))
            throw new CloudException(Expired);
        var service = data["webservices"]?["ckdatabasews"];
        var url = service is JsonValue ? service.ToString() : service?["url"]?.ToString();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var endpoint) || !region.Database(endpoint))
            throw new CloudException("This account did not provide a recognized iCloud Notes service. Use iCloud.com.");
        if (dsid != "" && id != dsid) throw new CloudException("Sign in again to switch accounts.");
        dsid = id;
        Account = data["dsInfo"]?["primaryEmail"]?.ToString() ?? data["dsInfo"]?["appleId"]?.ToString() ?? "iCloud";
        database = $"{endpoint.GetLeftPart(UriPartial.Authority)}/database/1/com.apple.notes/production/private/records/";
    }

    private async Task<JsonNode> Post(string url, JsonNode? data, CancellationToken token)
    {
        using var content = new StringContent(data?.ToJsonString() ?? "null", Encoding.UTF8, "application/json");
        using var response = await http.PostAsync(url, content, token).ConfigureAwait(false);
        if ((int)response.StatusCode is 401 or 403 or 421) throw new CloudException(Expired);
        if (response.StatusCode == HttpStatusCode.Conflict) throw new CloudException(Conflict);
        if (!response.IsSuccessStatusCode)
            throw new CloudException($"iCloud could not complete the request (HTTP {(int)response.StatusCode}). Try again or use iCloud.com.",
                response.StatusCode == HttpStatusCode.BadRequest);
        try
        {
            if (JsonNode.Parse(await response.Content.ReadAsByteArrayAsync(token)) is JsonObject json)
            {
                CheckStatus(json);
                return json;
            }
        }
        catch (JsonException) { /* Never include Apple's response body in an error. */ }
        throw new CloudException(data == null ? "Couldn’t verify the Apple session. Reload and try again."
            : "iCloud returned an unreadable response. Refresh and try again.", data?["query"] != null);
    }

    private static void CheckStatus(JsonNode record)
    {
        if (record["serverErrorCode"]?.ToString() is not { } code) return;
        throw new CloudException(code switch
        {
            "AUTHENTICATION_REQUIRED" or "AUTHENTICATION_FAILED" => Expired,
            "CONFLICT" or "SERVER_RECORD_CHANGED" or "OPLOCK" => Conflict,
            "QUOTA_EXCEEDED" => "Your iCloud storage is full.",
            _ => "iCloud declined the request. Refresh or use iCloud.com."
        }, code == "INVALID_ARGUMENTS");
    }

    private Task<JsonNode> Records(string action, JsonObject payload, CancellationToken token)
    {
        if (database == "") throw new CloudException(Expired);
        payload["zoneID"] = new JsonObject { ["zoneName"] = "Notes" };
        var url = $"{database}{action}{Query}&dsid={dsid}&remapEnums=true&getCurrentSyncToken=true";
        return Post(url, payload, token);
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static bool Flag(JsonNode? node) => node is JsonValue && node.ToString() is "1" or "true";
    private static string? Id(JsonNode? record) => Text((record as JsonObject)?["recordName"]);
    private static JsonNode? Value(JsonNode record, string name) =>
        ((record["fields"] as JsonObject)?[name] as JsonObject)?["value"];

    private static string Decode(JsonNode record, string name)
    {
        var data = Text(Value(record, name));
        if (string.IsNullOrEmpty(data)) return "";
        if (Text(record["fields"]?[name]?["type"]) == "STRING") return data;
        try { return new UTF8Encoding(false, true).GetString(Convert.FromBase64String(data)); }
        catch (Exception e) when (e is FormatException or DecoderFallbackException) { return ""; }
    }

    // Apple's recents index can mix Note and PasswordProtectedNote. Folder,
    // user-specific and attachment records are not editable note documents.
    private static Note? ParseNote(JsonObject row)
    {
        var id = Id(row);
        var type = Text(row["recordType"]);
        if (string.IsNullOrWhiteSpace(id) || Flag(row["deleted"]) || Text(row["reason"]) == "deleted") return null;
        if (type is not ("Note" or "PasswordProtectedNote"))
        {
            // Accept a projected summary without a type only if it has note fields.
            // Never authorize a write on the strength of this projection.
            if (row["recordType"] != null || (Value(row, "SnippetEncrypted") == null &&
                Value(row, "TextDataEncrypted") == null &&
                (Value(row, "TitleEncrypted") == null || Value(row, "Folder") == null))) return null;
        }
        var folder = Id(row["parent"]) ?? Id(Value(row, "Folder")) ?? Folder.Inbox;
        if (Flag(Value(row, "Deleted")) && folder != Folder.Trash) return null;
        var time = Value(row, "ModificationDate") ?? (row["modified"] as JsonObject)?["timestamp"];
        var modified = long.TryParse(time?.ToString(), out var ms) && ms is > 0 and < 253402300800000
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : DateTimeOffset.UnixEpoch;
        var locked = type == "PasswordProtectedNote" || Flag(Value(row, "IsPasswordProtected"))
            || Value(row, "CryptoInitializationVector") is not null;
        var shared = row["share"] is not null || Value(row, "Share") is not null;
        return new Note(id, folder, locked ? "Locked note" : Decode(row, "TitleEncrypted"),
            locked ? "" : Decode(row, "SnippetEncrypted"), modified,
            type == "Note" ? Text(row["recordChangeTag"]) : null,
            locked || shared ? null : Text(Value(row, "TextDataEncrypted")),
            locked || shared ? null : Text(Value(row, "ReplicaIDToNotesVersionDataEncrypted")), locked || shared);
    }

    public async Task<(List<Folder> Folders, List<Note> Notes)> ListAsync(CancellationToken token)
    {
        List<Note> notes;
        try { notes = await QueryNotes(true, token).ConfigureAwait(false); }
        catch (CloudException error) when (error.InvalidQuery)
        {
            // Only retry a read, never a write or an authentication failure.
            notes = await QueryNotes(false, token).ConfigureAwait(false);
        }
        var folders = await ResolveFolders(notes, token).ConfigureAwait(false);
        return (folders, notes);
    }

    private async Task<List<Note>> QueryNotes(bool useRecents, CancellationToken token)
    {
        var notes = new Dictionary<string, Note>();
        var seen = new HashSet<string>();
        var unexpectedRows = false;
        string? marker = null;
        do
        {
            var payload = new JsonObject
            {
                ["query"] = useRecents ? JsonNode.Parse("""
                    {
                      "recordType":"SearchIndexes",
                      "filterBy":[{"comparator":"EQUALS","fieldName":"indexName","fieldValue":{"type":"STRING","value":"recents"}}],
                      "sortBy":[{"fieldName":"modTime","ascending":false}]
                    }
                    """) : new JsonObject { ["recordType"] = "Note", ["filterBy"] = new JsonArray() },
                ["resultsLimit"] = marker == null ? 24 : 50,
                ["desiredKeys"] = useRecents
                    ? new JsonArray("TitleEncrypted", "SnippetEncrypted", "ModificationDate",
                        "Deleted", "LastViewedModificationDate", "MinimumSupportedNotesVersion", "Folder")
                    : new JsonArray("Folder", "TitleEncrypted", "SnippetEncrypted", "ModificationDate", "Deleted", "IsPasswordProtected")
            };
            if (marker != null) payload["continuationMarker"] = marker;
            var result = await Records("query", payload, token).ConfigureAwait(false);
            if (result["records"] is not JsonArray rows)
                throw new CloudException("iCloud didn’t return a note list. Reload and try again. (Notes list)", true);
            foreach (var item in rows)
            {
                if (item is not JsonObject row) { unexpectedRows = true; continue; }
                if (Text(row["serverErrorCode"]) is "NOT_FOUND" or "UNKNOWN_ITEM") continue;
                CheckStatus(row);
                if (Flag(row["deleted"]) || Text(row["reason"]) == "deleted") continue;
                if (ParseNote(row) is { } note) notes[note.Id] = note;
                else if (!Flag(Value(row, "Deleted"))) unexpectedRows = true;
            }
            marker = Text(result["continuationMarker"]);
            if (result["continuationMarker"] != null && marker == null)
                throw new CloudException("iCloud returned an unreadable page marker. Refresh and try again.", true);
            if (marker != null && (marker == "" || !seen.Add(marker) || seen.Count >= 1000))
                throw new CloudException("iCloud returned an incomplete list. Try refreshing.");
        } while (marker != null);

        if (unexpectedRows && notes.Count == 0)
            throw new CloudException("iCloud sent records but no recognizable notes. Your saved library hasn’t changed. (Notes list)", true);
        return notes.Values.ToList();
    }

    private async Task<List<Folder>> ResolveFolders(List<Note> notes, CancellationToken token)
    {
        // Folder is not queryable. Resolve the references from the notes instead.
        var folders = new List<Folder> { new(Folder.Inbox, "Notes") };
        var ids = notes.Select(n => n.FolderId).Distinct()
            .Where(id => id is not (Folder.Trash or Folder.Inbox));
        foreach (var batch in ids.Chunk(100))
        {
            // A missing folder name must not block access to the notes already fetched.
            JsonArray? rows;
            try { rows = (await Lookup(batch, token).ConfigureAwait(false))["records"] as JsonArray; }
            catch (CloudException e) when (e.InvalidQuery) { rows = null; }
            foreach (var id in batch)
            {
                var row = rows?.OfType<JsonObject>().FirstOrDefault(r => Id(r) == id && r["serverErrorCode"] == null);
                var title = row == null ? "" : Decode(row, "TitleEncrypted");
                folders.Add(new(id, string.IsNullOrWhiteSpace(title) ? "Unnamed folder" : title));
            }
        }
        return folders;
    }

    private Task<JsonNode> Lookup(string[] ids, CancellationToken token)
    {
        var records = new JsonArray();
        foreach (var id in ids) records.Add(new JsonObject { ["recordName"] = id });
        return Records("lookup", new JsonObject { ["records"] = records }, token);
    }

    public async Task<Note> GetAsync(string id, CancellationToken token)
    {
        var result = await Lookup([id], token).ConfigureAwait(false);
        var row = OneRecord(result, id, "iCloud couldn’t load this note. Refresh and try again.");
        return ParseNote(row) ?? throw new CloudException("This note is unavailable. Refresh your notes.");
    }

    private static JsonObject OneRecord(JsonNode result, string id, string message)
    {
        if (result["records"] is not JsonArray { Count: 1 } rows || rows[0] is not JsonObject record)
            throw new CloudException(message);
        CheckStatus(record);
        return Id(record) == id ? record : throw new CloudException(message);
    }

    private static JsonObject Field(string type, JsonNode value) => new() { ["type"] = type, ["value"] = value };
    private static JsonObject Encrypted(string text) => Field("ENCRYPTED_STRING", Convert.ToBase64String(Encoding.UTF8.GetBytes(text)));

    public async Task<Note> SaveAsync(Draft draft, CancellationToken token)
    {
        var note = draft.Original.Change(draft.Text);
        var date = note.Modified.ToUnixTimeMilliseconds();
        var fields = new JsonObject
        {
            ["TextDataEncrypted"] = Field("ENCRYPTED_BYTES", note.Document!),
            ["TitleEncrypted"] = Encrypted(note.Title),
            ["SnippetEncrypted"] = Encrypted(note.Snippet),
            ["ModificationDate"] = Field("TIMESTAMP", date)
        };
        var record = new JsonObject { ["recordType"] = "Note", ["recordName"] = note.Id, ["fields"] = fields };
        if (note.Tag == null)
        {
            fields["CreationDate"] = Field("TIMESTAMP", date);
            fields["Folder"] = Field("REFERENCE", new JsonObject { ["recordName"] = note.FolderId, ["action"] = "VALIDATE" });
        }
        else
        {
            record["recordChangeTag"] = note.Tag;
            if (note.ReplicaVersion != null)
                fields["ReplicaIDToNotesVersionDataEncrypted"] = Field("ENCRYPTED_BYTES", note.ReplicaVersion);
        }
        var operation = new JsonObject { ["operationType"] = note.Tag == null ? "create" : "update", ["record"] = record };
        var result = await Records("modify", new JsonObject { ["operations"] = new JsonArray(operation) }, token);
        OneRecord(result, note.Id, "Couldn’t confirm this save. Check iCloud before trying again.");
        var verified = await GetAsync(note.Id, token);
        if (verified.Read().Text != Note.Normalize(draft.Text) || string.IsNullOrEmpty(verified.Tag))
            throw new CloudException("Couldn’t verify the saved text. Check iCloud before retrying.");
        return verified;
    }
}
