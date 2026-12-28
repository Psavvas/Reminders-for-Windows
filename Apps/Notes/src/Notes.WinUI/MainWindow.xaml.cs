using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Notes.Core;
using Windows.System;
using Windows.UI;

namespace Notes.Windows;

public sealed record NoteRow(string Id, string Title, string Snippet, string FolderName, string Date,
    string Badge, Visibility PinVisibility);

public sealed partial class MainWindow : Window
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly DispatcherTimer checkpoint = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private LocalData preferences = new();
    private Library library = new();
    private ICloudClient? cloud;
    private bool demo, running, dialogOpen, painting, started, drawer, reading, closing, dirty;
    private string folder = Library.All;
    private string? current;
    private int selection;
    private bool Compact => Root.ActualWidth < (AppleStyle ? 685 : 770);
    private bool Narrow => Root.ActualWidth < (AppleStyle ? 915 : 1020);
    private bool InApp => Workspace.Visibility == Visibility.Visible;
    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
    private bool IsDraft => current != null && library.Drafts.ContainsKey(current);
    private FileStream? sessionLock;

    public MainWindow()
    {
        InitializeComponent();
        Editor.Loaded += (_, _) => QueueEditorStyle();
        Editor.SizeChanged += (_, _) => QueueEditorStyle();
        Editor.ActualThemeChanged += (_, _) => QueueEditorStyle();
        Workspace.PaneOpened += (_, _) => UpdatePaneDetails();
        Workspace.PaneClosed += (_, _) => UpdatePaneDetails();
        Title = "Notes for Windows";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Notes.ico"));
        AppWindow.Resize(new(1190, 780));
        Root.ActualThemeChanged += (_, _) => ApplyChrome();
        checkpoint.Tick += (_, _) =>
        {
            checkpoint.Stop();
            Persist();
            RenderList(false);
        };
        AppWindow.Closing += (_, e) =>
        {
            if (running || (dirty && !Persist()))
            {
                e.Cancel = true;
                if (running) Warn("Wait for the current request to finish before closing Notes.");
            }
        };
        Closed += (_, _) =>
        {
            closing = true;
            lifetime.Cancel();
            checkpoint.Stop();
            CloseBrowser();
            cloud?.Dispose();
            sessionLock?.Dispose();
        };
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (started) return;
        started = true;
        ApplyChrome();
        ApplyInterfaceStyle();
        if (Environment.GetCommandLineArgs().Contains("--demo"))
        {
            App.TestLog("Opening sample notes");
            try
            {
                if (App.IsTest)
                {
                    Root.RequestedTheme = ElementTheme.Light;
                    await Task.Delay(400);
                    await Snapshot("welcome");
                }
                StartDemo();
            }
            catch (Exception ex) when (App.IsTest)
            {
                App.TestLog(ex.ToString());
                Environment.Exit(1);
            }
            if (App.IsTest) await SmokeTestAsync();
            return;
        }
        try
        {
            Directory.CreateDirectory(LocalData.Root);
            sessionLock = new FileStream(Path.Combine(LocalData.Root, "session.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
            preferences = LocalData.Load();
            ApplyInterfaceStyle();
            Root.RequestedTheme = (ElementTheme)preferences.Theme;
            RegionPicker.SelectedIndex = preferences.China ? 1 : 0;
            if (preferences.LastAccount != null)
            {
                OpenOffline();
                await RunAsync(() => ConnectAsync(true));
            }
        }
        catch (Exception)
        {
            SignIn.IsEnabled = false;
            Warn("Couldn’t open local data. Close other Notes windows and check access to the NotesForWindows folder.");
        }
    }

    private void ApplyChrome()
    {
        AppWindow.TitleBar.PreferredTheme = Root.ActualTheme == ElementTheme.Dark ? TitleBarTheme.Dark : TitleBarTheme.Light;
    }

    private void StartDemo()
    {
        demo = true;
        library = Samples.Create();
        Enter("Sample notes", "No iCloud connection");
    }

    private void OpenOffline()
    {
        library = LocalData.LoadLibrary(preferences.LastAccount!);
        Enter("iCloud", "Offline · drafts on this PC");
    }

    private void Enter(string account, string status)
    {
        Welcome.Visibility = BrowserPanel.Visibility = Visibility.Collapsed;
        Workspace.Visibility = Visibility.Visible;
        Alert.IsOpen = false;
        AccountLabel.Text = account;
        SyncStatus.Text = status;
        RecentSort.IsChecked = preferences.Order == SortOrder.Modified;
        AlphaSort.IsChecked = preferences.Order == SortOrder.Title;
        OldSort.IsChecked = preferences.Order == SortOrder.Oldest;
        Web.Visibility = WebMenu.Visibility = Show(!demo);
        TrashSample.Visibility = Show(demo);
        ChooseFolder(Library.All);
    }

    private void DemoClick(object sender, RoutedEventArgs e) => StartDemo();

    private void Warn(string message)
    {
        Alert.Message = message;
        Alert.Visibility = Visibility.Visible;
        Alert.IsOpen = true;
    }

    private void DismissAlert(InfoBar sender, InfoBarClosedEventArgs e) => Alert.Visibility = Visibility.Collapsed;

    private async Task RunAsync(Func<Task> action)
    {
        if (running || closing) return;
        running = true;
        Workspace.IsHitTestVisible = false;
        if (InApp) { Editor.IsEnabled = Rows.IsEnabled = Search.IsEnabled = false; }
        Busy.Visibility = Visibility.Visible;
        ConnectButton.IsEnabled = SignIn.IsEnabled = false;
        try
        {
            Alert.IsOpen = false;
            await action();
        }
        catch (CloudException ex) { Warn(ex.Message); }
        catch (InvalidDataException)
        {
            Warn(BrowserPanel.Visibility == Visibility.Visible
                ? "Couldn’t open the saved library on this PC. Your local files have been left in place."
                : "This note can’t be saved by the native editor. Open iCloud Notes to preserve its formatting.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            if (!closing) Warn("Can’t reach iCloud. Check your connection and try again. Any unsent changes remain in Drafts.");
        }
        catch (Exception)
        {
            Warn(BrowserPanel.Visibility == Visibility.Visible
                ? "Couldn’t complete the iCloud connection. Reload the Apple page and try again."
                : "Couldn’t complete this action. Check WebView2 and local storage, or open iCloud Notes.");
        }
        finally
        {
            running = false;
            Workspace.IsHitTestVisible = true;
            Editor.IsEnabled = Rows.IsEnabled = Search.IsEnabled = true;
            Busy.Visibility = Visibility.Collapsed;
            ConnectButton.IsEnabled = SignIn.IsEnabled = true;
        }
    }

    private bool Persist()
    {
        if (demo || preferences.LastAccount == null) return true;
        try
        {
            LocalData.SaveLibrary(preferences.LastAccount, library);
            dirty = false;
            if (IsDraft) EditStatus.Text = "Draft saved on this PC";
            return true;
        }
        catch (Exception)
        {
            dirty = true;
            Warn("Couldn’t save on this PC. Check disk space and folder permissions. Copy any edits before closing.");
            return false;
        }
    }

    private void OnResize(object sender, SizeChangedEventArgs e)
    {
        if (started) LayoutPanes();
    }

    private void LayoutPanes()
    {
        if (!Narrow || !AppleStyle) drawer = false;
        if (!AppleStyle && pinnedPane != !Narrow)
        {
            pinnedPane = !Narrow;
            Workspace.PaneDisplayMode = Narrow ? NavigationViewPaneDisplayMode.LeftCompact : NavigationViewPaneDisplayMode.Left;
            Workspace.IsPaneOpen = !Narrow;
        }
        SideWidth.Width = new GridLength(AppleStyle && !Narrow ? 242 : 0);
        var list = AppleStyle ? 300 : Math.Clamp((Root.ActualWidth - (Narrow ? 48 : 234)) * 0.385, 305, 430);
        ListWidth.Width = Compact ? (reading ? new GridLength(0) : new GridLength(1, GridUnitType.Star)) : new GridLength(list);
        EditorWidth.Width = Compact && !reading ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        ShowFolders.Visibility = Show(AppleStyle && Narrow);
        Sidebar.Visibility = Show(AppleStyle && (drawer || !Narrow));
        Sidebar.Width = drawer ? Math.Min(Root.ActualWidth, 255) : double.NaN;
        Sidebar.HorizontalAlignment = drawer ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        Grid.SetColumnSpan(Sidebar, drawer ? 3 : 1);
        Canvas.SetZIndex(Sidebar, 2);
        Canvas.SetZIndex(Scrim, 1);
        Scrim.Visibility = Show(drawer);
        Back.Visibility = Show(Compact);
        ListPane.Visibility = Show(!Compact || !reading);
        EditorPane.Visibility = Show(!Compact || reading);
    }

    private void ToggleFolders(object sender, RoutedEventArgs e) { drawer = !drawer; LayoutPanes(); }
    private void BackClick(object sender, RoutedEventArgs e) { reading = false; LayoutPanes(); }

    private string FolderLabel(string id) => id switch
    {
        Library.All => demo ? "All Notes" : "All iCloud",
        Library.Pinned => "Pinned",
        Library.Unsent => "Drafts",
        Folder.Trash => "Recently Deleted",
        _ => library.Folders.Find(f => f.Id == id)?.Name ?? "Notes"
    };

    private void RenderFolders()
    {
        if (!AppleStyle) { RenderWindowsFolders(); return; }
        Folders.Children.Clear();
        var counts = library.Counts();
        void Add(string id, string glyph, Color color)
        {
            var label = FolderLabel(id);
            var count = counts.GetValueOrDefault(id);
            var panel = new Grid { ColumnSpacing = 10 };
            panel.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            panel.ColumnDefinitions.Add(new());
            panel.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            panel.Children.Add(new Border
            {
                Width = 24, Height = 24, CornerRadius = new(12), Background = new SolidColorBrush(color),
                Child = new FontIcon { Glyph = glyph, FontSize = 13, Foreground = new SolidColorBrush(Colors.White) }
            });
            var name = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var number = new TextBlock { Text = count.ToString(), FontSize = 12, Opacity = 0.68, VerticalAlignment = VerticalAlignment.Center };
            panel.Children.Add(name);
            panel.Children.Add(number);
            Grid.SetColumn(name, 1);
            Grid.SetColumn(number, 2);
            var button = new Button
            {
                Style = (Style)Application.Current.Resources[id == folder ? "CurrentFolder" : "SubtleButtonStyle"],
                Content = panel, Padding = new(8, 7, 12, 7), CornerRadius = new(11),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(button, $"{label}, {count}");
            button.Click += (_, _) => ChooseFolder(id);
            Folders.Children.Add(button);
        }
        Add(Library.All, "\uE8A5", Color.FromArgb(255, 53, 121, 246));
        Add(Library.Pinned, "\uE718", Color.FromArgb(255, 239, 157, 13));
        Add(Library.Unsent, "\uE70F", Color.FromArgb(255, 136, 88, 206));
        Add(Folder.Trash, "\uE74D", Color.FromArgb(255, 132, 133, 139));
        Folders.Children.Add(new Border { Style = (Style)Application.Current.Resources["FolderDivider"] });
        Folders.Children.Add(new TextBlock { Text = "FOLDERS", Margin = new(8, 3, 0, 5), FontSize = 11, Opacity = 0.65 });
        foreach (var item in library.Folders) Add(item.Id, "\uE8B7", Color.FromArgb(255, 221, 150, 9));
    }

    private void ChooseFolder(string id)
    {
        folder = id;
        drawer = reading = false;
        painting = true;
        Search.Text = "";
        painting = false;
        LayoutPanes();
        RenderList(true);
    }

    private void RenderList(bool open)
    {
        if (!InApp) return;
        RenderFolders();
        FolderTitle.Text = FolderLabel(folder);
        var rows = library.Visible(folder, Search.Text, preferences.Order).Select(note =>
        {
            var local = note.Modified.LocalDateTime;
            var date = local.Date == DateTime.Today ? local.ToShortTimeString() :
                local.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : local.ToShortDateString();
            return new NoteRow(note.Id, note.Label, note.Protected ? "Open in iCloud Notes" :
                note.Snippet.Length == 0 ? "No additional text" : note.Snippet,
                FolderLabel(note.FolderId), date, library.Drafts.ContainsKey(note.Id) ? "Draft" : "", Show(library.Pins.Contains(note.Id)));
        }).ToList();
        var selected = rows.Find(r => r.Id == current) ?? (open ? rows.FirstOrDefault() : null);
        painting = true;
        Rows.ItemsSource = rows.Cast<object>().ToList();
        Rows.SelectedItem = selected;
        painting = false;
        Empty.Text = rows.Count > 0 ? "" : Search.Text.Length != 0 ? "No matches" : "No notes";
        Count.Text = rows.Count == 1 ? "1 note" : $"{rows.Count} notes";
        if (open)
        {
            if (selected == null && reading) { reading = false; LayoutPanes(); }
            OpenNote(selected?.Id);
        }
    }

    private void QueryChanged(TextBox sender, TextBoxTextChangingEventArgs e)
    {
        if (!painting && started && InApp) RenderList(true);
    }

    private void SortClick(object sender, RoutedEventArgs e)
    {
        preferences.Order = (SortOrder)int.Parse((string)((RadioMenuFlyoutItem)sender).Tag);
        if (!demo) SavePreferences();
        RenderList(false);
    }

    private void SavePreferences()
    {
        try { preferences.Save(); }
        catch (Exception) { Warn("Couldn’t save your preferences on this PC."); }
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!painting && Rows.SelectedItem is NoteRow row && current != row.Id) OpenNote(row.Id);
    }

    private void RowClick(object sender, ItemClickEventArgs e)
    {
        if (current != ((NoteRow)e.ClickedItem).Id) OpenNote(((NoteRow)e.ClickedItem).Id);
        reading = true;
        LayoutPanes();
    }

    private void Shortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!InApp || running || dialogOpen) return;
        args.Handled = true;
        switch (sender.Key)
        {
            case VirtualKey.N: NewNote(); break;
            case VirtualKey.F:
                drawer = reading = false;
                LayoutPanes();
                Search.Focus(FocusState.Keyboard);
                Search.SelectAll();
                break;
            case VirtualKey.S when Save.IsEnabled: SaveCurrent(false); break;
            case VirtualKey.R: Refresh(); break;
        }
    }
}
