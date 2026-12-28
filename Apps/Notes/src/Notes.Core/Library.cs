using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Notes.Core;

public sealed record Folder(string Id, string Name)
{
    public const string Inbox = "DefaultFolder-CloudKit";
    public const string Trash = "TrashFolder-CloudKit";
}

public sealed record Note(string Id, string FolderId, string Title, string Snippet,
    DateTimeOffset Modified, string? Tag = null, string? Document = null, string? ReplicaVersion = null,
    bool Protected = false)
{
    [JsonIgnore]
    public bool Deleted => FolderId == Folder.Trash;
    [JsonIgnore]
    public string Label => string.IsNullOrWhiteSpace(Title) ? "New Note" : Title;

    public static Note New(string folder) => new(Guid.NewGuid().ToString("D").ToUpperInvariant(),
        folder == Folder.Trash ? Folder.Inbox : folder, "", "", DateTimeOffset.UtcNow);

    public Note Preview(string text, DateTimeOffset modified)
    {
        var lines = text.Split('\n', 2);
        var snippet = lines.Length == 2 ? lines[1].Replace('\n', ' ').Trim() : "";
        var length = Math.Min(snippet.Length, 120);
        if (length > 0 && char.IsHighSurrogate(snippet[length - 1])) length--;
        return this with { Title = lines[0], Snippet = snippet[..length], Modified = modified };
    }

    // A search should not expand and parse every opened note on each keystroke.
    // Replacing an immutable record invalidates its cached preview automatically.
    private sealed record Decoded(AppleDocument.Preview Preview);
    private static readonly ConditionalWeakTable<Note, Decoded> Previews = new();

    public (string Text, bool Editable) Read()
    {
        if (Protected) return ("", false);
        var preview = Previews.GetValue(this, static note => new(AppleDocument.Inspect(note.Document))).Preview;
        return (preview.Text ?? "", preview.Editable && !Deleted && !string.IsNullOrEmpty(Tag));
    }

    public static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    public Note Change(string text)
    {
        text = Normalize(text);
        if (Protected || Deleted || (Tag is not null && !Read().Editable) || (Tag is null && Document is not null))
            throw new InvalidDataException("Open this note in iCloud to edit it.");
        return Preview(text, DateTimeOffset.UtcNow) with { Document = AppleDocument.Write(Document, text) };
    }
}

public sealed record Draft(Note Original, string Text, DateTimeOffset Modified)
{
    [JsonIgnore]
    public Note Summary => Original.Preview(Text, Modified);
    public bool ConflictsWith(Note? latest) => Original.Tag != latest?.Tag;
}

public enum SortOrder { Modified, Title, Oldest }

public sealed class Library
{
    public List<Folder> Folders { get; set; } = [];
    public Dictionary<string, Note> Notes { get; set; } = [];
    public Dictionary<string, Draft> Drafts { get; set; } = [];
    public HashSet<string> Pins { get; set; } = [];

    public const string All = ":all", Pinned = ":pins", Unsent = ":drafts";

    private IEnumerable<Note> Entries() => Notes.Values.Where(n => !Drafts.ContainsKey(n.Id))
        .Concat(Drafts.Values.Select(d => d.Summary));

    public Dictionary<string, int> Counts()
    {
        var counts = new Dictionary<string, int> { [Unsent] = Drafts.Count };
        void Add(string id) => counts[id] = counts.GetValueOrDefault(id) + 1;
        foreach (var note in Entries())
        {
            Add(note.FolderId);
            if (note.Deleted) continue;
            Add(All);
            if (Pins.Contains(note.Id)) Add(Pinned);
        }
        return counts;
    }

    public IEnumerable<Note> Visible(string folder, string search = "", SortOrder sort = SortOrder.Modified)
    {
        var query = search.Trim();
        var result = Entries()
            .Where(n => folder switch
            {
                All => !n.Deleted,
                Pinned => !n.Deleted && Pins.Contains(n.Id),
                Unsent => Drafts.ContainsKey(n.Id),
                _ => n.FolderId == folder
            })
            .Where(n => query.Length == 0 || n.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || n.Snippet.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || (Drafts.TryGetValue(n.Id, out var draft) ? draft.Text : n.Read().Text)
                    .Contains(query, StringComparison.CurrentCultureIgnoreCase));
        var ordered = result.OrderByDescending(n => Pins.Contains(n.Id));
        return sort switch
        {
            SortOrder.Title => ordered.ThenBy(n => n.Label, StringComparer.CurrentCultureIgnoreCase),
            SortOrder.Oldest => ordered.ThenBy(n => n.Modified),
            _ => ordered.ThenByDescending(n => n.Modified)
        };
    }

    public void Refresh(List<Folder> folders, IEnumerable<Note> notes)
    {
        var refreshed = notes.ToDictionary(n => n.Id);
        foreach (var summary in refreshed.Values)
        {
            if (summary.Tag != null && Notes.TryGetValue(summary.Id, out var cached)
                && cached.Tag == summary.Tag && cached.Document != null && !summary.Protected)
                refreshed[summary.Id] = cached;
        }
        Notes = refreshed;
        Folders = folders;
        Pins.RemoveWhere(id => !Notes.ContainsKey(id) && !Drafts.ContainsKey(id));
    }
}
