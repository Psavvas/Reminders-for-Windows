using System.Text;
using ICloud.Shared;
using WireMessage = ICloud.Shared.DocumentCodec.WireMessage;

namespace Notes.Core;

// The document codec and replica remapping are adapted from Reminders for Windows.
// The native editor must never flatten rich text into a plain string on save.
internal static partial class AppleDocument
{
    private const int MaxFields = 65_536;
    internal readonly record struct Preview(string? Text, bool Editable);

    internal static Preview Inspect(string? encoded)
    {
        if (string.IsNullOrEmpty(encoded)) return default;
        string? text = null;
        try
        {
            var document = WireMessage.Read(DocumentCodec.Expand(encoded), MaxFields);
            var version = document.Message(2);
            var content = version.Message(3);
            text = new UTF8Encoding(false, true).GetString(content.Blob(2));
            var editable = document.HasOnly(8, 18) && document.Integer(1) == 0
                && version.HasOnly(8, 16, 26) && version.Integer(1) == 0 && version.Integer(2) == 0
                && content.HasOnly(18, 26, 34, 42) && CanEditText(content, text);
            return new(text, editable);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or DecoderFallbackException
            or FormatException or OverflowException or InvalidOperationException)
        {
            return new(text, false);
        }
    }

    private static bool CanEditText(WireMessage content, string text)
    {
        if (text.Length > 250_000 || text.IndexOfAny(['\ufffc', '\0', '\r', '\u2028', '\u2029']) >= 0) return false;
        var nodes = content.Messages(3);
        if (nodes.Count < 2 || nodes[^1].Message(1).Integer(2) != uint.MaxValue ||
            nodes[^1].Integer(2) != 0 || nodes[0].Integer(2) != 0) return false;
        var clocks = content.Message(4).Messages(1);
        if (clocks.Any(c => c.Blob(1).Length != 16) || nodes[0].Message(1).Integer(1) != 0
            || nodes[0].Message(1).Integer(2) != 0) return false;
        var live = 0UL;
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (node.Message(1).Integer(1) > (ulong)clocks.Count || node.Message(3).Integer(1) > (ulong)clocks.Count)
                return false;
            if (node.Integer(4) == 0) live = checked(live + node.Integer(2));
            if (node.Integers(5).Any(child => child <= (ulong)i || child >= (ulong)nodes.Count)) return false;
        }
        if (live != (ulong)text.Length) return false;
        var length = 0;
        foreach (var run in content.Messages(5))
        {
            // Standard paragraph and character styles, including typography,
            // emphasis and timestamps. Exclude attachments and unknown objects.
            if (!run.HasOnly(8, 18, 26, 40, 48, 56, 64, 74, 82, 88, 104, 112)) return false;
            foreach (var paragraph in run.Messages(2))
                if (paragraph.Integer(1) == 103 || paragraph.Messages(5).Count != 0) return false; // native checklist
            var count = checked((int)run.Integer(1));
            if (count == 0 || count > text.Length - length) return false;
            length += count;
            if (length < text.Length && char.IsLowSurrogate(text[length])) return false;
        }
        return length == text.Length;
    }

    internal static string Write(string? original, string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 250_000 ||
            text.IndexOfAny(['\ufffc', '\0', '\r', '\u2028', '\u2029']) >= 0)
            throw new InvalidDataException("Use iCloud Notes for this content.");
        if (original is not null)
        {
            var preview = Inspect(original);
            if (!preview.Editable) throw new InvalidDataException("Use iCloud Notes to preserve formatting.");
            if (preview.Text == text) return original;
        }
        string result;
        try
        {
            result = original is null ? DocumentCodec.Encode(text)
                : DocumentCodec.Edit(original, text, UpdateFormatting, MaxFields);
        }
        catch (Exception error) when (error is FormatException or InvalidDataException or IOException or OverflowException or InvalidOperationException)
        {
            throw new InvalidDataException("Open this note in iCloud to preserve its content.", error);
        }
        if (Inspect(result) != new Preview(text, true)) throw new InvalidDataException("Could not verify the note.");
        return result;
    }
}
