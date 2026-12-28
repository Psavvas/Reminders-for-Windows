using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Text;
using Notes.Core;
using Windows.ApplicationModel.DataTransfer;

namespace Notes.Windows;

public sealed partial class MainWindow
{
    private string? displayedNote;
    private string displayedText = "";
    private bool displaying, styling, styleQueued;

    private string EditorText
    {
        get
        {
            // RichEdit stores CR paragraph breaks and one non-deletable final
            // paragraph mark. Strip just that mark, keeping the user's blank lines.
            Editor.TextDocument.GetText(TextGetOptions.AllowFinalEop, out var value);
            var text = Note.Normalize(value);
            return text.EndsWith('\n') ? text[..^1] : text;
        }
    }

    private void DisplayText(string? id, string text, bool editable)
    {
        var document = Editor.TextDocument;
        if (displayedNote != id || displayedText != text)
        {
            displaying = true;
            try
            {
                Editor.IsReadOnly = false;
                displayedNote = id;
                displayedText = text;
                document.SetText(TextSetOptions.None, text.Replace('\n', '\r'));
                document.Selection.SetRange(0, 0);
                FormatEditor();
                // Undo must never restore another note's content.
                document.ClearUndoRedoHistory();
                QueueEditorStyle();
            }
            finally { displaying = false; }
        }
        Editor.IsReadOnly = !editable;
        EmptyEditor.Visibility = Show(editable && text.Length == 0);
    }

    // WinUI applies the control's default font when its template becomes
    // visible. Recheck the ranges after layout and after a completed keystroke.
    private void QueueEditorStyle()
    {
        if (styleQueued || closing) return;
        styleQueued = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            styleQueued = false;
            if (closing || current == null || !InApp) return;
            var document = Editor.TextDocument;
            bool clean = !document.CanUndo() && !document.CanRedo();
            FormatEditor();
            if (clean) document.ClearUndoRedoHistory();
        });
    }

    private void FormatEditor()
    {
        // Only the first logical paragraph is a heading, however many visual
        // lines it wraps onto. The saved document receives plain text only.
        var document = Editor.TextDocument;
        var end = displayedText.Length + 1;
        var newline = displayedText.IndexOf('\n');
        var boundary = newline < 0 ? end : newline + 1;
        styling = true;
        document.BatchDisplayUpdates();
        try
        {
            void StyleRange(int start, int stop, bool title)
            {
                var range = document.GetRange(start, stop);
                var size = title ? 20f : 12f; // points
                var bold = title ? FormatEffect.On : FormatEffect.Off;
                if (range.CharacterFormat.Bold != bold) range.CharacterFormat.Bold = bold;
                if (range.CharacterFormat.Size != size) range.CharacterFormat.Size = size;
                var paragraph = range.ParagraphFormat;
                var after = title ? 6f : 0f;
                if (paragraph.SpaceAfter != after) paragraph.SpaceAfter = after;
                var spacing = title ? 1f : 1.14f;
                if (paragraph.LineSpacingRule != LineSpacingRule.Multiple || Math.Abs(paragraph.LineSpacing - spacing) > 0.01f)
                    paragraph.SetLineSpacing(LineSpacingRule.Multiple, spacing);
            }
            StyleRange(0, boundary, true);
            if (boundary < end) StyleRange(boundary, end, false);
        }
        finally
        {
            document.ApplyDisplayUpdates();
            styling = false;
        }
    }

    private async void OpenNote(string? id)
    {
        var request = ++selection;
        current = id;
        var draft = id == null ? null : library.Drafts.GetValueOrDefault(id);
        var note = id == null ? null : library.Notes.GetValueOrDefault(id);
        var conflict = draft != null && draft.ConflictsWith(note);
        var missing = note is { Document: null, Protected: false } && draft == null;
        var loading = missing && cloud != null;
        var (text, editable) = note?.Read() ?? ("", false);
        if (draft != null) { text = draft.Text; editable = true; }
        if (text.Length == 0 && draft == null && note != null)
            text = note.Title + (note.Snippet.Length == 0 ? "" : "\n" + note.Snippet);
        DisplayText(id, text, editable);
        Editor.Visibility = Tools.Visibility = More.Visibility = Save.Visibility = Show(id != null);
        NoNote.Visibility = Show(id == null);
        PinIcon.Glyph = id != null && library.Pins.Contains(id) ? "\uE77A" : "\uE718";
        Bullet.IsEnabled = Check.IsEnabled = editable;
        Save.IsEnabled = editable && !conflict && draft != null && !string.IsNullOrWhiteSpace(text);
        Duplicate.IsEnabled = editable && !string.IsNullOrWhiteSpace(text);
        Discard.IsEnabled = draft != null;
        TrashSample.IsEnabled = draft == null && note != null;
        TrashSample.Text = note?.Deleted == true ? "Restore to Notes" : "Move to Recently Deleted";
        DateLabel.Text = (draft?.Modified ?? note?.Modified)?.LocalDateTime.ToString("f") ?? "";
        EditStatus.Text = loading ? "Opening note…" : id == null ? "" : draft != null
            ? (demo ? "Sample draft" : "Draft on this PC") : demo ? "Sample note" :
            cloud == null ? "Offline" : "iCloud";
        Notice.Visibility = Show(conflict || (id != null && !editable && !loading));
        SaveCopy.Visibility = Show(conflict);
        EditCopy.Visibility = Show(!editable && !loading && !conflict && note is { Protected: false, Deleted: false }
            && !string.IsNullOrWhiteSpace(note.Read().Text));
        SeeCloud.Visibility = Show(conflict && note != null);
        OpenApple.Visibility = Show(!demo && !conflict);
        NoticeText.Text = conflict ? "Your draft differs from iCloud. The original won’t be overwritten."
            : note?.Deleted == true ? "This note is in Recently Deleted."
            : missing && cloud == null ? "Only a preview is available offline. Reconnect to load this note."
            : note?.Protected == true ? "Open this note in iCloud Notes to view or edit it."
            : EditCopy.Visibility == Visibility.Visible
                ? "Use iCloud Notes to edit the original, or make a text copy without formatting or attachments."
                : "Only a preview is available. Open iCloud Notes to edit the original.";
        if (loading)
        {
            try
            {
                var fetched = await cloud!.GetAsync(id!, lifetime.Token);
                if (closing || request != selection) return;
                if (fetched.Document == null && !fetched.Protected)
                    fetched = fetched with { Protected = true };
                library.Notes[id!] = fetched;
                Persist();
                OpenNote(id);
            }
            catch (Exception)
            {
                if (closing || request != selection) return;
                EditStatus.Text = "Preview only";
                Notice.Visibility = OpenApple.Visibility = Visibility.Visible;
                NoticeText.Text = "Couldn’t load this note. Refresh to try again or open iCloud Notes.";
            }
        }
    }

    private void EditorChanged(RichEditBox sender, RichEditBoxTextChangingEventArgs e)
    {
        if (displaying || styling || closing || current == null || sender.IsReadOnly || !InApp) return;
        var text = EditorText;
        if (displayedText == text) return;
        displayedText = text;
        EmptyEditor.Visibility = Show(text.Length == 0);
        QueueEditorStyle();
        var original = library.Drafts.GetValueOrDefault(current)?.Original ?? library.Notes[current];
        var draft = new Draft(original, text, DateTimeOffset.Now);
        library.Drafts[current] = draft;
        Save.IsEnabled = !string.IsNullOrWhiteSpace(text) && !draft.ConflictsWith(library.Notes.GetValueOrDefault(current));
        Duplicate.IsEnabled = !string.IsNullOrWhiteSpace(text);
        Discard.IsEnabled = true;
        TrashSample.IsEnabled = false;
        EditStatus.Text = demo ? "Sample draft" : "Saving draft…";
        dirty = !demo;
        checkpoint.Stop();
        checkpoint.Start();
    }

    // Pasting should follow the same title/body rules as typing. Do not
    // import RTF, links or embedded objects that the text editor cannot save.
    private async void PasteText(object sender, TextControlPasteEventArgs e)
    {
        e.Handled = true;
        if (running || Editor.IsReadOnly || current == null) return;
        var request = selection;
        var caret = Editor.TextDocument.Selection;
        var start = caret.StartPosition;
        var end = caret.EndPosition;
        try
        {
            var clipboard = Clipboard.GetContent();
            if (!clipboard.Contains(StandardDataFormats.Text)) return;
            var text = await clipboard.GetTextAsync();
            if (closing || running || request != selection || Editor.IsReadOnly || !InApp ||
                start != caret.StartPosition || end != caret.EndPosition || text.Length == 0) return;
            caret.SetText(TextSetOptions.None, Note.Normalize(text).Replace('\n', '\r'));
            caret.SetRange(caret.EndPosition, caret.EndPosition);
        }
        catch (Exception) { if (!closing) Warn("Couldn’t paste the clipboard text. Try copying it again."); }
    }

    private void EditCopyClick(object sender, RoutedEventArgs e)
    {
        if (running || current == null || !library.Notes.TryGetValue(current, out var source) ||
            source.Protected || source.Deleted || IsDraft) return;
        var text = source.Read().Text.Replace("\ufffc", "").Replace('\u2028', '\n').Replace('\u2029', '\n');
        if (string.IsNullOrWhiteSpace(text)) return;
        var copy = Note.New(source.FolderId);
        current = copy.Id;
        library.Drafts.Add(copy.Id, new(copy, text, DateTimeOffset.Now));
        Persist();
        ChooseFolder(Library.Unsent);
        reading = true;
        LayoutPanes();
        Editor.Focus(FocusState.Programmatic);
    }

    private void NewClick(object sender, RoutedEventArgs e) => NewNote();
    private void NewNote()
    {
        var destination = library.Folders.Any(f => f.Id == folder) ? folder : Folder.Inbox;
        var note = Note.New(destination);
        current = note.Id;
        library.Drafts.Add(note.Id, new(note, "", DateTimeOffset.Now));
        if (destination != folder) folder = Library.All;
        painting = true;
        Search.Text = "";
        painting = false;
        RenderList(true);
        Rows.ScrollIntoView(Rows.SelectedItem);
        reading = true;
        drawer = false;
        LayoutPanes();
        Editor.Focus(FocusState.Programmatic);
    }

    private void SaveClick(object sender, RoutedEventArgs e) => SaveCurrent(false);
    private void DuplicateClick(object sender, RoutedEventArgs e) => SaveCurrent(true);

    private async void SaveCurrent(bool copy)
    {
        if (current is not { } id || running || Editor.IsReadOnly || string.IsNullOrWhiteSpace(EditorText)) return;
        if (!demo && cloud == null)
        {
            Persist();
            Warn("Your draft is on this PC. Reconnect with Refresh before saving to iCloud.");
            return;
        }
        var ready = library.Drafts.GetValueOrDefault(id);
        if (!copy && (ready == null || ready.ConflictsWith(library.Notes.GetValueOrDefault(id)))) return;
        if (!demo && !preferences.EnableWrites)
        {
            var result = await Dialog("Save to iCloud?", "This preview uses an unofficial iCloud interface. Back up important notes first. Save sends your edits to your Apple account. Drafts stay on this PC until you save.", "Enable saving");
            if (result != ContentDialogResult.Primary) return;
            preferences.EnableWrites = true;
            SavePreferences();
        }
        var draft = copy ? new Draft(Note.New(Folder.Inbox), EditorText, DateTimeOffset.Now) : ready!;
        checkpoint.Stop();
        if (!Persist()) return;
        await RunAsync(async () =>
        {
            var saved = demo ? draft.Original.Change(draft.Text) with { Tag = "sample" }
                : await cloud!.SaveAsync(draft, lifetime.Token);
            library.Notes[saved.Id] = saved;
            library.Drafts.Remove(id);
            if (copy)
            {
                folder = Library.All;
                painting = true;
                Search.Text = "";
                painting = false;
            }
            else if (folder == Library.Unsent) folder = Library.All;
            current = saved.Id;
            Persist();
            RenderList(true);
            EditStatus.Text = demo ? "Saved in sample notes" : "Saved to iCloud";
        });
    }

    private async void SeeCloudClick(object sender, RoutedEventArgs e)
    {
        if (current == null || cloud == null) return;
        await RunAsync(async () =>
        {
            var latest = await cloud.GetAsync(current, lifetime.Token);
            var text = latest.Read().Text;
            await Dialog("iCloud version", string.IsNullOrEmpty(text) ? latest.Label + "\n" + latest.Snippet : text);
        });
    }

    private async void DiscardClick(object sender, RoutedEventArgs e)
    {
        if (current == null || !IsDraft) return;
        if (await Dialog("Discard this draft?", "This removes your unsaved edits from this PC. The iCloud note stays as it is.", "Discard") != ContentDialogResult.Primary) return;
        library.Drafts.Remove(current);
        if (!library.Notes.ContainsKey(current)) library.Pins.Remove(current);
        Persist();
        RenderList(true);
    }

    private void PinClick(object sender, RoutedEventArgs e)
    {
        if (current == null) return;
        if (!library.Pins.Remove(current)) library.Pins.Add(current);
        Persist();
        RenderList(true);
    }

    private void CopyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var data = new DataPackage();
            data.SetText(EditorText);
            Clipboard.SetContent(data);
            EditStatus.Text = "Copied to clipboard";
        }
        catch (Exception) { Warn("Couldn’t copy the note. Try again."); }
    }

    private void TrashClick(object sender, RoutedEventArgs e)
    {
        if (!demo || current == null || IsDraft) return;
        var item = library.Notes[current];
        library.Notes[current] = item with { FolderId = item.Deleted ? Folder.Inbox : Folder.Trash };
        RenderList(true);
    }

    private void BulletClick(object sender, RoutedEventArgs e) => MarkLine(false);
    private void CheckClick(object sender, RoutedEventArgs e) => MarkLine(true);
    private void MarkLine(bool task)
    {
        if (Editor.IsReadOnly || current == null || running) return;
        var text = EditorText;
        var caret = Editor.TextDocument.Selection;
        var start = Math.Min(caret.StartPosition, text.Length);
        var pos = start == 0 ? 0 : text.LastIndexOf('\n', start - 1) + 1;
        var prefix = text.Substring(pos, Math.Min(2, text.Length - pos));
        var old = prefix is "• " or "☐ " or "☑ " ? 2 : 0;
        var next = task ? prefix switch { "☐ " => "☑ ", "☑ " => "", _ => "☐ " } : prefix == "• " ? "" : "• ";
        Editor.TextDocument.GetRange(pos, pos + old).SetText(TextSetOptions.None, next);
        Editor.Focus(FocusState.Keyboard);
        var target = Math.Clamp(start + next.Length - old, pos + next.Length, text.Length + next.Length - old);
        caret.SetRange(target, target);
    }
}
