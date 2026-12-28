using Notes.Core;
using WireMessage = ICloud.Shared.DocumentCodec.WireMessage;
using System.IO.Compression;

internal static class EditingChecks
{
    public static void Run(Action<bool, string> check)
    {
        var original = Samples.FormattedNote() with { Tag = "apple" };
        check(original.Read() == ("Trip\nBring tea 🍋", true), "Open an Apple-style title and formatted body for editing");
        check(original.Change(original.Read().Text).Document == original.Document, "Leave unchanged styled documents byte-identical");
        const string edited = "Travel plans\nPlease bring tea 🍋 and cake";
        var saved = original.Change(edited);
        check(saved.Read() == (edited, true), "Edit both title and body with UTF-16 ranges");
        var content = Decode(saved);
        var runs = content.Messages(5);
        check(runs[0].Integer(1) == 13 && runs[0].Message(2).Blob(9).All(b => b == 1)
            && runs.Skip(1).All(r => r.Message(2).Blob(9).All(b => b == 2))
            && runs.All(r => r.Integer(13) == 2468), "Preserve paragraph identifiers and timestamps");
        var offset = 0;
        string bold = "";
        foreach (var run in runs)
        {
            var length = checked((int)run.Integer(1));
            if (run.Integer(5) == 1) bold += edited.Substring(offset, length);
            offset += length;
        }
        check(offset == edited.Length && bold == "tea", "Retain inline emphasis between separate changes");
        check(content.Messages(3).Count(n => n.Integer(4) != 0) == 3, "Retain the original merge history");
        var again = saved.Change("Travel plans\nBring tea 🍎");
        check(again.Read() == ("Travel plans\nBring tea 🍎", true), "Reopen and edit a formatted note again");
        foreach (var (name, update) in BlockedEdits())
        {
            var unsupported = WithChangedRun(saved, update);
            check(unsupported.Read() == (edited, false), $"Keep {name} readable without enabling an overwrite");
            try { unsupported.Change("New text"); throw new Exception("Wrote unsupported content"); }
            catch (InvalidDataException) { /* Expected before a CloudKit request is possible. */ }
        }
        var titleOnly = original.Change("Trip").Change("Trip\nBody");
        check(Decode(titleOnly).Messages(5).Last().HasOnly(8), "A new body does not inherit title formatting");
    }

    private static IEnumerable<(string, Action<WireMessage>)> BlockedEdits()
    {
        yield return ("attachments", run => run.SetBlob(12, [8, 0]));
        yield return ("system attachments", run => run.SetBlob(15, [8, 0]));
        yield return ("native checklist items", run =>
        {
            var paragraph = run.Message(2);
            paragraph.SetInteger(1, 103);
            run.SetMessage(2, paragraph);
        });
        yield return ("unrecognized metadata", run => run.SetInteger(90, 4));
        yield return ("incomplete style ranges", run => run.SetInteger(1, 2));
    }

    private static Note WithChangedRun(Note source, Action<WireMessage> change)
    {
        var content = Decode(source);
        var runs = content.Messages(5);
        change(runs[0]);
        content.SetMessages(5, runs);
        var version = new WireMessage();
        version.SetMessage(3, content);
        var document = new WireMessage();
        document.SetMessage(2, version);
        return source with { Document = Convert.ToBase64String(document.Write()) };
    }

    private static WireMessage Decode(Note note)
    {
        using var source = new MemoryStream(Convert.FromBase64String(note.Document!));
        using var reader = new ZLibStream(source, CompressionMode.Decompress);
        using var output = new MemoryStream();
        reader.CopyTo(output);
        return WireMessage.Read(output.ToArray()).Message(2).Message(3);
    }
}
