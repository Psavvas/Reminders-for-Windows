using System.Text;
using ICloud.Shared;
using static ICloud.Shared.DocumentCodec;

namespace Reminders.Core;

internal static class AppleDocument
{
    public static string Edit(string? original, string text)
    {
        if (original is null) return Encode(text);
        if (Decode(original) == text) return original;
        try
        {
            return DocumentCodec.Edit(original, text, PlainText);
        }
        catch (Exception error) when (error is FormatException or InvalidDataException or IOException or OverflowException or InvalidOperationException)
        {
            throw CoreException.Bad("This reminder's text document could not be edited safely. Refresh it or edit the text on an Apple device.").WithPresentation("ErrorReminderDocumentEditUnsafe");
        }
    }

    private static IEnumerable<WireMessage> PlainText(WireMessage _, string text)
    {
        if (text.Length == 0) yield break;
        var run = new WireMessage();
        run.SetInteger(1, (ulong)text.Length);
        yield return run;
    }

    public static string Encode(string text) => DocumentCodec.Encode(text);

    public static string? Decode(string? value)
    {
        if (value is null || value.Length > MaxBytes * 2) return null;
        try
        {
            var data = Expand(value); var raw = Field(Field(Field(data, 2), 3), 2) ?? Field(Field(data, 3), 2) ?? Field(data, 2);
            return raw is null ? null : new UTF8Encoding(false, true).GetString(raw);
        }
        catch (Exception e) when (e is FormatException or InvalidDataException or IOException or DecoderFallbackException) { return null; }
    }
    private static byte[]? Field(byte[]? data, ulong wanted)
    {
        if (data is null) return null; var pos = 0;
        while (pos < data.Length)
        {
            var tag = Varint(data, ref pos); if (tag >> 3 == 0) throw new InvalidDataException();
            switch (tag & 7)
            {
                case 0: Varint(data, ref pos); break;
                case 1: pos = checked(pos + 8); break;
                case 2:
                    var length = Varint(data, ref pos); if (length > (ulong)(data.Length - pos)) throw new InvalidDataException();
                    if (tag >> 3 == wanted) return data.AsSpan(pos, (int)length).ToArray(); pos += (int)length; break;
                case 5: pos = checked(pos + 4); break;
                default: throw new InvalidDataException();
            }
            if (pos > data.Length) throw new InvalidDataException();
        }
        return null;
    }
}
