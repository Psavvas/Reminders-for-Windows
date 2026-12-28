using System.Text;
using WireMessage = ICloud.Shared.DocumentCodec.WireMessage;

namespace Notes.Core;

internal static partial class AppleDocument
{
    // Match the first line and the body separately so
    // replacing a title cannot consume the first paragraph's style or vice versa.
    private static IEnumerable<WireMessage> UpdateFormatting(WireMessage content, string text)
    {
        var original = Encoding.UTF8.GetString(content.Blob(2));
        var runs = content.Messages(5);
        var styles = new WireMessage[original.Length];
        var position = 0;
        foreach (var run in runs)
        {
            var count = checked((int)run.Integer(1));
            Array.Fill(styles, run, position, count);
            position += count;
        }

        var updated = new WireMessage?[text.Length];
        static int BodyOffset(string value)
        {
            var newline = value.IndexOf('\n');
            return newline < 0 ? value.Length : newline + 1;
        }
        var oldBody = BodyOffset(original);
        var newBody = BodyOffset(text);
        MatchStyles(original.AsSpan(0, oldBody), text.AsSpan(0, newBody), styles.AsSpan(0, oldBody), updated.AsSpan(0, newBody));
        MatchStyles(original.AsSpan(oldBody), text.AsSpan(newBody), styles.AsSpan(oldBody), updated.AsSpan(newBody));

        for (var start = 0; start < text.Length;)
        {
            var end = start + 1;
            while (end < text.Length && updated[end] == updated[start]) end++;
            // Clone even when one source run has split into multiple pieces.
            // Preserve its original paragraph UUID, font, emphasis and timestamp.
            var run = updated[start] is { } source ? WireMessage.Read(source.Write(), MaxFields) : new WireMessage();
            run.SetInteger(1, (ulong)(end - start));
            yield return run;
            start = end;
        }
    }

    private static void MatchStyles(ReadOnlySpan<char> oldText, ReadOnlySpan<char> newText,
        ReadOnlySpan<WireMessage> styles, Span<WireMessage?> output)
    {
        int left = 0, oldEnd = oldText.Length, newEnd = newText.Length;
        while (left < oldEnd && left < newEnd && oldText[left] == newText[left])
        {
            output[left] = styles[left];
            left++;
        }
        while (oldEnd > left && newEnd > left && oldText[oldEnd - 1] == newText[newEnd - 1])
            output[--newEnd] = styles[--oldEnd];

        // For separated edits retain styles on matching interior text too. Cap
        // the diff table so a large paste cannot allocate quadratic memory.
        var width = newEnd - left + 1;
        var cells = (long)(oldEnd - left + 1) * width;
        if (oldEnd > left && newEnd > left && cells <= 2_000_000)
        {
            var lengths = new int[cells];
            for (int i = oldEnd - 1; i >= left; i--)
            for (int j = newEnd - 1; j >= left; j--)
            {
                int k = (i - left) * width + j - left;
                lengths[k] = oldText[i] == newText[j] ? 1 + lengths[k + width + 1]
                    : Math.Max(lengths[k + 1], lengths[k + width]);
            }
            for (int i = left, j = left; i < oldEnd && j < newEnd;)
            {
                int k = (i - left) * width + j - left;
                if (oldText[i] == newText[j]) output[j++] = styles[i++];
                else if (lengths[k + width] > lengths[k + 1]) i++;
                else j++;
            }
        }
        else if (cells > 2_000_000 && oldEnd > left && newEnd > left && styles[oldEnd - 1] != styles[left])
        {
            // Avoid guessing across many styles on a large replacement.
            throw new InvalidDataException("Save this edit in smaller steps or as a copy.");
        }

        for (var i = 0; i < newText.Length; i++)
        {
            if (i > 0 && char.IsLowSurrogate(newText[i])) output[i] = output[i - 1];
            if (output[i] != null) continue;
            // Replacements inherit the replaced span. Typing after a newline
            // starts normal text. Never extend a link over newly typed text.
            var source = i == left && left < oldEnd ? styles[left]
                : i > 0 ? (newText[i - 1] == '\n' ? null : output[i - 1])
                : styles.Length == 0 ? null : styles[0];
            if (source != null && !source.HasField(9)) output[i] = source;
        }
    }
}
