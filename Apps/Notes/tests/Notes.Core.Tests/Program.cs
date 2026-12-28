using Notes.Core;

static void Check(bool ok, string test)
{
    if (!ok) throw new Exception(test);
    Console.WriteLine("PASS  " + test);
}

var note = Note.New(Folder.Inbox).Change("One 🍋\nTwo") with { Tag = "v1" };
Check(note.Read() == ("One 🍋\nTwo", true), "Plain document round-trip with UTF-16 ranges");
var edit = note.Change("Revised\nThree\nFour").Change("Revised\nThree");
Check(edit.Read() == ("Revised\nThree", true) && edit.Snippet == "Three", "Repeated text edits");
Check(edit.Change(edit.Read().Text).Document == edit.Document, "Unchanged text preserves original bytes");
Check(!(note with { Document = "invalid" }).Read().Editable && !(note with { Protected = true }).Read().Editable,
    "Unknown and protected documents stay read-only");
var library = new Library();
var other = Note.New("work").Change("Lunch") with { Tag = "v3" };
library.Drafts.Add(note.Id, new Draft(note, "Revised\nLocal changes", DateTimeOffset.UtcNow));
library.Refresh([], [note with { Tag = "v2" }, other]);
Check(library.Drafts[note.Id].ConflictsWith(library.Notes[note.Id]), "Refresh detects stale draft");
Check(library.Visible(Library.All, "local").Single().Title == "Revised", "Draft overlays remote row");
library.Pins.Add(other.Id);
Check(library.Visible(Library.Pinned).Single() == other && library.Visible("work").Single() == other, "Pins and folders");
library.Refresh([], []);
Check(library.Visible(Library.Unsent).Single().Id == note.Id, "Local changes survive remote deletion");

await CloudChecks.Run(Check);

var latest = Note.New("main").Change("Road trip\n" + new string('a', 150) + "\nDenver") with { Tag = "v4" };
var summary = latest with { Document = null };
library.Notes[latest.Id] = latest;
library.Refresh([], [summary]);
Check(library.Visible(Library.All, "denver").Single().Id == latest.Id, "Full-text search in opened notes");
library.Refresh([], [summary with { Tag = "v5" }]);
Check(library.Notes[latest.Id].Document == null, "Evict a cached body if its version changes");
var roundTrip = System.Text.Json.JsonSerializer.Deserialize<Library>(System.Text.Json.JsonSerializer.Serialize(library))!;
Check(roundTrip.Drafts[note.Id].Text == library.Drafts[note.Id].Text, "Draft persistence");
var rich = note with { Document = Convert.ToBase64String(Convert.FromHexString(
    "12201A1E120248691A0210001A0210021A0A0A0610FFFFFFFF0F10002A0408022801")) };
Check(rich.Read() == ("Hi", false), "Incomplete merge metadata keeps the text readable and original protected");
var counts = library.Counts();
Check(counts[Library.Unsent] == 1 && counts[Library.All] == library.Visible(Library.All).Count(), "Folder counts include drafts once");
var windows = Note.New(Folder.Inbox).Change("Title\r\nFirst\rSecond\nThird") with { Tag = "v6" };
Check(windows.Read() == ("Title\nFirst\nSecond\nThird", true) && windows.Title == "Title", "Normalize Windows and WinUI line endings");
var samples = Samples.Create();
Check(samples.Visible(Folder.Trash).Count() == 1 && samples.Visible(Library.All).Count() == 7
    && samples.Visible(Library.All).First().Read().Text.Contains("Lisbon"), "Sample library separates Recently Deleted");
EditingChecks.Run(Check);
