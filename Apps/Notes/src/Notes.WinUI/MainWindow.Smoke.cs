using Microsoft.UI.Xaml;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Notes.Core;

namespace Notes.Windows;

public sealed partial class MainWindow
{
    // Only reached on explicit --demo --smoke. Never capture a signed-in window.
    private async Task SmokeTestAsync()
    {
        if (!demo) return;
        App.TestLog("Checking sample library");
        try
        {
            await Task.Delay(1000);
            App.TestLog($"Notes: {library.Notes.Count}, rows: {Rows.Items.Count}, selected: {Rows.SelectedIndex}, text length: {EditorText.Length}");
            await Snapshot("notes");
            if (Rows.Items.Count != 7 || current == null || EditorText.Length < 60 || EditorText != library.Notes[current].Read().Text)
                throw new InvalidOperationException("The sample library did not open.");
            if (AppleStyle || !Workspace.IsPaneVisible || Workspace.MenuItems.Count < 6 || Editor.IsReadOnly)
                throw new InvalidOperationException("The editable Windows view is not the default.");
            var document = Editor.TextDocument;
            void Replace(int start, int end, string text) => document.GetRange(start, end).SetText(TextSetOptions.None, text);
            var invalidStyle = false;
            void CheckStyle()
            {
                int start = EditorText.IndexOf('\n') + 1;
                var title = document.GetRange(0, 1).CharacterFormat;
                var body = document.GetRange(start, start + 1).CharacterFormat;
                App.TestLog($"Editor title {title.Size} pt {title.Bold}, paragraph {body.Size} pt {body.Bold}");
                if (start == 0 || title.Size <= body.Size || title.Bold != FormatEffect.On || body.Bold != FormatEffect.Off)
                    invalidStyle = true;
            }
            CheckStyle();
            var existing = current;
            preferences.AppleStyle = true;
            ApplyInterfaceStyle();
            await Task.Delay(500);
            await Snapshot("apple");
            if (Workspace.IsPaneVisible || Sidebar.Visibility != Visibility.Visible)
                throw new InvalidOperationException("The Apple-style sidebar did not open.");
            Replace(EditorText.Length, EditorText.Length, "\r☐ Pack sunscreen");
            await Task.Delay(100);
            preferences.AppleStyle = false;
            ApplyInterfaceStyle();
            if (!IsDraft || !EditorText.Contains("☐ Pack sunscreen") || current != existing || !Save.IsEnabled)
                throw new InvalidOperationException("Changing layouts lost the draft.");
            SaveCurrent(false);
            OpenNote(existing);
            if (IsDraft || Editor.IsReadOnly || !EditorText.Contains("☐ Pack sunscreen") || library.Notes.Count != 8)
                throw new InvalidOperationException("An existing note could not be edited in place.");
            App.TestLog("Windows default, style switching and existing note edit passed");
            Root.RequestedTheme = ElementTheme.Dark;
            await Task.Delay(500);
            await Snapshot("dark");
            CheckStyle();
            AppWindow.Resize(new(530, 720));
            await Task.Delay(500);
            if (!Compact) throw new InvalidOperationException("Compact layout did not activate.");
            await Snapshot("compact");
            reading = true;
            LayoutPanes();
            await Task.Delay(300);
            await Snapshot("compact-editor");
            CheckStyle();
            NewNote();
            if (EditorText != "" || document.CanUndo()) throw new InvalidOperationException("A new note retained old text or undo history.");
            Replace(0, 0, "Test note\rBread\r\r");
            await Task.Delay(100);
            if (EditorText != "Test note\nBread\n\n" || !IsDraft || library.Drafts[current!].Text != EditorText)
                throw new InvalidOperationException($"Multiline editing changed the text or blank lines. Length={EditorText.Length}, draft={IsDraft}");
            CheckStyle();
            Replace(15, 17, "");
            Replace(9, 10, "");
            await Task.Delay(100);
            if (EditorText != "Test noteBread" || document.GetRange(10, 11).CharacterFormat.Bold != FormatEffect.On)
                throw new InvalidOperationException("Joining the first two lines failed.");
            Replace(9, 9, "\r");
            await Task.Delay(100);
            CheckStyle();
            document.Selection.SetRange(10, 10);
            MarkLine(true);
            if (!IsDraft || EditorText != "Test note\n☐ Bread") throw new InvalidOperationException($"Draft editing failed. Draft: {IsDraft}, length: {EditorText.Length}");
            SaveCurrent(false);
            Search.Text = "Bread";
            await Task.Delay(300);
            if (IsDraft || Rows.Items.Count != 2) throw new InvalidOperationException($"Saving or searching failed. Draft: {IsDraft}, matches: {Rows.Items.Count}");
            var plainId = current!;
            var locked = Note.New(Folder.Inbox) with { Protected = true, Title = "Locked note" };
            library.Notes.Add(locked.Id, locked);
            ChooseFolder(Library.All);
            OpenNote(locked.Id);
            if (!Editor.IsReadOnly || Save.IsEnabled || Notice.Visibility != Visibility.Visible || EditorText != locked.Title)
                throw new InvalidOperationException("A locked note was not shown read-only.");
            OpenNote(plainId);
            if (Editor.IsReadOnly || EditorText != "Test note\n☐ Bread")
                throw new InvalidOperationException("Returning to a plain note after a locked note failed.");
            var formatted = Samples.FormattedNote();
            library.Notes.Add(formatted.Id, formatted);
            OpenNote(formatted.Id);
            if (Editor.IsReadOnly || EditorText != "Trip\nBring tea 🍋")
                throw new InvalidOperationException("Formatted note opened read-only.");
            Replace(0, 4, "Weekend trip");
            Replace(EditorText.Length, EditorText.Length, " and cake");
            await Task.Delay(100);
            CheckStyle();
            SaveCurrent(false);
            OpenNote(formatted.Id);
            if (IsDraft || EditorText != "Weekend trip\nBring tea 🍋 and cake" || Editor.IsReadOnly)
                throw new InvalidOperationException("Formatted note did not save in place.");
            App.TestLog("Existing formatted note edited, saved and reopened");
            var unverified = formatted with { Tag = null };
            library.Notes[unverified.Id] = unverified;
            OpenNote(unverified.Id);
            if (!Editor.IsReadOnly || EditCopy.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Missing safe copy action.");
            EditCopyClick(EditCopy, new RoutedEventArgs());
            if (!IsDraft || Editor.IsReadOnly || EditorText != "Trip\nBring tea 🍋" || current == unverified.Id
                || library.Notes[unverified.Id] != unverified)
                throw new InvalidOperationException("A text copy must be independent of the original.");
            if (invalidStyle) throw new InvalidOperationException("The first line did not render as a heading.");
            App.TestLog("Sample library checks passed");
            Close();
        }
        catch (Exception e)
        {
            App.TestLog(e.ToString());
            Environment.Exit(1);
        }
    }

    private async Task Snapshot(string name)
    {
        App.TestLog("Rendering " + name);
        var bitmap = new RenderTargetBitmap();
        Root.UpdateLayout();
        App.TestLog($"Surface {Root.ActualWidth} × {Root.ActualHeight}");
        await bitmap.RenderAsync(Root).AsTask().WaitAsync(TimeSpan.FromSeconds(12));
        App.TestLog("Encoding " + name);
        using var stream = File.Create(name + ".png");
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream.AsRandomAccessStream());
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, (await bitmap.GetPixelsAsync()).ToArray());
        await encoder.FlushAsync();
    }
}
