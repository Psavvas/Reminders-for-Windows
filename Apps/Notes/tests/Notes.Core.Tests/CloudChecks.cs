using Notes.Core;
using System.Net;
using System.Text.Json.Nodes;

internal static class CloudChecks
{
    private sealed class Apple : HttpMessageHandler
    {
        public readonly Queue<Func<Uri, JsonNode?, JsonNode>> Requests = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var json = JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct));
            var reply = Requests.Dequeue()(request.RequestUri!, json);
            return new(HttpStatusCode.OK) { Content = new StringContent(reply.ToJsonString()) };
        }
    }

    private static JsonNode Session(string service) => new JsonObject
    {
        ["dsInfo"] = new JsonObject { ["dsid"] = "1234" },
        ["webservices"] = new JsonObject { ["ckdatabasews"] = new JsonObject { ["url"] = service } }
    };

    public static async Task Run(Action<bool, string> check)
    {
        var region = new Region(false);
        check(!region.Allows(new("https://icloud.com.other.invalid/")) && !region.Allows(new("http://www.icloud.com/"))
            && !region.Allows(new("https://user@www.apple.com/")) && !region.Allows(new("https://apple.com:8443/"))
            && region.Allows(new("https://idmsa.apple.com/")), "Sign-in restricts navigation to secure Apple sites");
        const string query = "https://p10-ckdatabasews.icloud.com/database/1/com.apple.notes/production/private/records/query";
        var china = new Region(true);
        check(region.IsNotesRead(query + "?dsid=1234", 200)
            && region.IsNotesRead(query.Replace("records/query", "changes/zone"), 200)
            && region.IsNotesRead(query.Replace("query", "lookup"), 200)
            && china.IsNotesRead(query.Replace("icloud.com", "icloud.com.cn"), 200),
            "Recognize a successful Notes read for the selected Apple region");
        check(!region.IsNotesRead(query, 403) && !china.IsNotesRead(query, 200)
            && !region.IsNotesRead(query.Replace("https:", "http:"), 200)
            && !region.IsNotesRead(query.Replace("icloud.com", "icloud.com.example.org"), 200)
            && !region.IsNotesRead(query.Replace("com.apple.notes", "com.apple.reminders"), 200)
            && !region.IsNotesRead(query.Replace("query", "modify"), 200)
            && !region.IsNotesRead(query.Replace("private", "shared"), 200),
            "Do not trigger automatic sign-in on unrelated, untrusted or failed requests");
        var handler = new Apple();
        using var client = new ICloudClient(region, handler, "NotesTests/1.0");
        handler.Requests.Enqueue((_, _) => Session("https://p10-ckdatabasews.icloud.com.example.org"));
        try { await client.ValidateAsync(default); throw new Exception("Accepted wrong service"); }
        catch (CloudException) { check(true, "Reject untrusted CloudKit destination"); }
        handler.Requests.Enqueue((url, _) =>
        {
            check(url.AbsolutePath.EndsWith("/validate") && url.Host == "setup.icloud.com", "Validate browser session");
            return Session("https://p10-ckdatabasews.icloud.com");
        });
        await client.ValidateAsync(default);
        handler.Requests.Enqueue((url, data) =>
        {
            check(url.AbsolutePath == "/database/1/com.apple.notes/production/private/records/query"
                && data!["zoneID"]!["zoneName"]!.ToString() == "Notes" &&
                data["query"]!["recordType"]!.ToString() == "SearchIndexes" &&
                data["query"]!["filterBy"]![0]!["fieldValue"]!["value"]!.ToString() == "recents",
                "Use Apple’s recents index in the private Notes zone");
            return JsonNode.Parse("""
                {"records":[{"recordName":"x","recordType":"Note","recordChangeTag":"a","fields":{
                    "Folder":{"value":{"recordName":"work"}},"TitleEncrypted":{"value":"SGVsbG8="}
                }}],"continuationMarker":"next"}
                """)!;
        });
        handler.Requests.Enqueue((_, data) =>
        {
            check(data!["continuationMarker"]!.ToString() == "next", "CloudKit pagination");
            return JsonNode.Parse("""{"records":[]}""")!;
        });
        handler.Requests.Enqueue((_, _) => JsonNode.Parse("""
            {"records":[{"recordName":"work","fields":{"TitleEncrypted":{"value":"V29yaw=="}}}]}
            """)!);
        var (folders, notes) = await client.ListAsync(default);
        check(notes.Single().Title == "Hello" && folders.Last().Name == "Work", "Decode notes and referenced folders");
        handler.Requests.Enqueue((_, _) => JsonNode.Parse("""{"serverErrorCode":"INVALID_ARGUMENTS"}""")!);
        handler.Requests.Enqueue((_, data) =>
        {
            check(data!["query"]!["recordType"]!.ToString() == "Note",
                "Fall back to the Note query if the recents index is unavailable");
            return JsonNode.Parse("""{"records":[]}""")!;
        });
        await client.ListAsync(default);
        for (int i = 0; i < 2; i++)
            handler.Requests.Enqueue((_, _) => JsonNode.Parse("""{"records":[],"continuationMarker":"stuck"}""")!);
        try { await client.ListAsync(default); throw new Exception("Accepted incomplete listing"); }
        catch (CloudException) { check(handler.Requests.Count == 0, "Reject a repeated page cursor"); }
        // A single auxiliary row used to abort Open in app before a note body was loaded.
        handler.Requests.Enqueue((_, _) => JsonNode.Parse("""
            {"records":[
              {"recordName":"folder","recordType":"Folder","fields":{"TitleEncrypted":{"value":"Rm9sZGVy"}}},
              {"recordName":"x","recordType":"Note","fields":{"TitleEncrypted":{"value":"SGVsbG8="}}},
              {"recordName":"attachment","recordType":"Attachment","fields":{}},
              {"recordType":"Note","fields":{}},
              {"recordName":"gone","recordType":"Note","deleted":true},
              {"recordName":"y","fields":{"TitleEncrypted":{"value":"V29ybGQ="},"Folder":{"value":{"recordName":"DefaultFolder-CloudKit"}}}}
            ]}
            """)!);
        var mixed = await client.ListAsync(default);
        check(mixed.Notes.Count == 2 && mixed.Notes.Select(n => n.Title).Order().SequenceEqual(["Hello", "World"]),
            "Import valid note summaries from mixed and partially typed CloudKit pages");
        handler.Requests.Enqueue((_, _) => JsonNode.Parse("""
            {"records":[
              {"recordName":"locked","recordType":"PasswordProtectedNote","recordChangeTag":"l","fields":{
                "TitleEncrypted":{"value":"U2VjcmV0"},"SnippetEncrypted":{"value":"U2VjcmV0"},
                "TextDataEncrypted":{"value":"private"},"ReplicaIDToNotesVersionDataEncrypted":{"value":"private"}}},
              {"recordName":"gone","recordType":"Note","fields":{"Deleted":{"value":1}}},
              {"recordName":"trash","recordType":"Note","parent":{"recordName":"TrashFolder-CloudKit"},
                "fields":{"Deleted":{"value":1},"Folder":{"value":{"recordName":"DefaultFolder-CloudKit"}}}},
              {"recordName":"normal","recordType":"Note","recordChangeTag":"n","parent":{"recordName":"team"},
                "fields":{"Folder":{"value":{"recordName":"old"}},"TitleEncrypted":{"type":"STRING","value":"List"}}}
            ]}
            """)!);
        handler.Requests.Enqueue((_, data) =>
        {
            check(data!["records"]!.AsArray().Single()!["recordName"]!.ToString() == "team",
                "Use the current parent before a stale folder reference");
            return JsonNode.Parse("""{"records":[{"recordName":"team","serverErrorCode":"UNKNOWN_ITEM"}]}""")!;
        });
        var page = await client.ListAsync(default);
        var library = new Library();
        library.Refresh(page.Folders, page.Notes);
        var locked = library.Notes["locked"];
        check(locked.Protected && locked.Title == "Locked note" && locked.Snippet == "" && locked.Document == null
            && locked.ReplicaVersion == null && !locked.Read().Editable, "Keep locked contents out of the native cache");
        check(library.Visible(Library.All).Count() == 2 && library.Visible(Folder.Trash).Single().Id == "trash"
            && library.Visible("team").Single().Title == "List" && library.Folders.Last().Name == "Unnamed folder",
            "Missing folder names and deleted rows do not block the library");
        try { await client.SaveAsync(new(locked, "Oops", DateTimeOffset.Now), default); throw new Exception("Saved locked note"); }
        catch (InvalidDataException) { check(handler.Requests.Count == 0, "Refuse to write a locked note"); }

        var document = Samples.FormattedNote().Document;
        handler.Requests.Enqueue((_, data) =>
        {
            check(data!["records"]![0]!["recordName"]!.ToString() == "normal", "Open the ordinary note from a mixed list");
            return JsonNode.Parse($$$"""
                {"records":[{"recordName":"normal","recordType":"Note","recordChangeTag":"n",
                  "parent":{"recordName":"team"},"fields":{"TextDataEncrypted":{"value":"{{{document}}}"}} }]}
                """)!;
        });
        var opened = await client.GetAsync(library.Visible("team").Single().Id, default);
        check(opened.Read() == ("Trip\nBring tea 🍋", true), "An ordinary note remains readable and editable alongside locked notes");
        JsonNode? updated = null;
        handler.Requests.Enqueue((_, data) =>
        {
            var op = data!["operations"]!.AsArray().Single()!;
            updated = op["record"]!.DeepClone();
            check(op["operationType"]!.ToString() == "update" && updated["recordName"]!.ToString() == "normal"
                && updated["recordChangeTag"]!.ToString() == "n" && updated["fields"]!["Folder"] == null,
                "Edit an existing formatted note in place with its original change tag");
            updated["recordChangeTag"] = "v2";
            return new JsonObject { ["records"] = new JsonArray(updated.DeepClone()) };
        });
        handler.Requests.Enqueue((_, _) => new JsonObject { ["records"] = new JsonArray(updated) });
        var changed = await client.SaveAsync(new(opened, "New trip\nBring tea 🍋", DateTimeOffset.Now), default);
        check(changed.Tag == "v2" && changed.Read() == ("New trip\nBring tea 🍋", true),
            "Verify the existing note's edited text and new version after saving");
        handler.Requests.Enqueue((_, _) => JsonNode.Parse("""{"records":[{"recordName":"other","recordType":"Note"}]}""")!);
        try { await client.GetAsync("normal", default); throw new Exception("Accepted unrelated note"); }
        catch (CloudException) { check(handler.Requests.Count == 0, "An individual lookup must match the requested note"); }

        handler.Requests.Enqueue((_, _) => JsonNode.Parse("""{"records":null}""")!);
        handler.Requests.Enqueue((_, _) => JsonNode.Parse("""{"records":[{"recordType":"Attachment","recordName":"a"}]}""")!);
        try { await client.ListAsync(default); throw new Exception("Treated missing results as an empty library"); }
        catch (CloudException error)
        {
            check(handler.Requests.Count == 0 && error.Message.Contains("Notes list"),
                "Do not replace a library with an unreadable result or report an editor error");
        }
        handler.Requests.Enqueue((_, _) => JsonNode.Parse("""{"serverErrorCode":"AUTHENTICATION_REQUIRED"}""")!);
        try { await client.ListAsync(default); throw new Exception("Accepted expired account"); }
        catch (CloudException) { check(handler.Requests.Count == 0, "Authentication failures do not trigger a fallback query"); }

        JsonNode? stored = null;
        handler.Requests.Enqueue((_, data) =>
        {
            var op = data!["operations"]![0]!;
            stored = op["record"]!.DeepClone();
            stored["recordChangeTag"] = "server-tag";
            check(op["operationType"]!.ToString() == "create" && stored["fields"]!["CreationDate"] != null
                && stored["fields"]!["Folder"]!["value"]!["recordName"]!.ToString() == "work", "Create in current folder");
            return new JsonObject { ["records"] = new JsonArray(stored.DeepClone()) };
        });
        handler.Requests.Enqueue((_, _) => new JsonObject { ["records"] = new JsonArray(stored) });
        var saved = await client.SaveAsync(new(Note.New("work"), "Test\nBody", DateTimeOffset.Now), default);
        check(saved.Tag == "server-tag" && saved.Read().Text == "Test\nBody", "Read after write");
        handler.Requests.Enqueue((_, data) =>
        {
            var op = data!["operations"]![0]!;
            check(op["operationType"]!.ToString() == "update" && op["record"]!["recordChangeTag"]!.ToString() == saved.Tag,
                "Require optimistic concurrency on edits");
            return JsonNode.Parse("""{"records":[{"serverErrorCode":"CONFLICT"}]}""")!;
        });
        try { await client.SaveAsync(new(saved, "Oops", DateTimeOffset.Now), default); throw new Exception("Accepted conflict"); }
        catch (CloudException) { check(handler.Requests.Count == 0, "Never replay a conflicting write"); }
    }
}
