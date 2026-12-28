using ICloud.Shared;
using System.Net.Http;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Notes.Core;

namespace Notes.Windows;

public sealed partial class MainWindow
{
    private const string Privacy = """
        Notes for Windows is an independent preview. Apple does not endorse it. Apple’s private iCloud interfaces may change. Back up important notes before using the native editor.

        Apple handles sign-in and two-factor verification in WebView2. The app uses iCloud session cookies in memory to contact Apple directly. Your web profile may remember your sign-in.

        Note previews, opened notes, pins and drafts are stored under %LOCALAPPDATA%\NotesForWindows, encrypted for your Windows account. Anyone signed in to this Windows account can open saved notes offline.

        Save sends your edits to iCloud. Refresh checks for changes. Sign out in Settings to clear this account’s local data and the app’s web profile. Sample notes stay in memory.
        """;

    private async Task<ContentDialogResult> Dialog(string title, string message, string? action = null)
    {
        if (dialogOpen) return ContentDialogResult.None;
        dialogOpen = true;
        try
        {
            return await new ContentDialog
            {
                XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme, Title = title,
                Content = new ScrollViewer { MaxHeight = 390, Content = new TextBlock
                    { Text = message, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true } },
                CloseButtonText = action == null ? "Close" : "Cancel", PrimaryButtonText = action ?? ""
            }.ShowAsync();
        }
        finally { dialogOpen = false; }
    }

    private async void PrivacyClick(object sender, RoutedEventArgs e) => await Dialog("Notes for Windows", Privacy);

    private async void SettingsClick(object sender, RoutedEventArgs e)
    {
        if (running || dialogOpen) return;
        var theme = new ComboBox
        {
            Header = "Theme", ItemsSource = new[] { "Match Windows", "Light", "Dark" },
            SelectedIndex = (int)Root.RequestedTheme, HorizontalAlignment = HorizontalAlignment.Stretch
        };
        theme.SelectionChanged += (_, _) =>
        {
            Root.RequestedTheme = (ElementTheme)theme.SelectedIndex;
            if (!demo) { preferences.Theme = theme.SelectedIndex; SavePreferences(); }
        };
        var layout = new ComboBox
        {
            Header = "Interface style", ItemsSource = new[] { "Windows", "Apple-style" },
            SelectedIndex = AppleStyle ? 1 : 0, HorizontalAlignment = HorizontalAlignment.Stretch
        };
        layout.SelectionChanged += (_, _) =>
        {
            preferences.AppleStyle = layout.SelectedIndex == 1;
            ApplyInterfaceStyle();
            if (!demo) SavePreferences();
        };
        var panel = new StackPanel { Spacing = 16 };
        panel.Children.Add(layout);
        panel.Children.Add(theme);
        var version = typeof(MainWindow).Assembly.GetName().Version!;
        var check = new Button { Content = "Check for Notes updates" };
        var status = new TextBlock { Text = $"Notes for Windows {version.ToString(3)}", TextWrapping = TextWrapping.Wrap };
        var releaseLink = new HyperlinkButton { Visibility = Visibility.Collapsed };
        panel.Children.Add(status);
        panel.Children.Add(check);
        panel.Children.Add(releaseLink);
        using var updateCheck = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        check.Click += async (_, _) =>
        {
            check.IsEnabled = false;
            releaseLink.Visibility = Visibility.Collapsed;
            status.Text = "Checking GitHub…";
            try
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Notes-for-Windows/" + version);
                var item = await WindowsReleases.LatestAsync(client, WindowsReleases.NotesPrefix, updateCheck.Token);
                if (item is null) { status.Text = "No public Notes release is available yet."; return; }
                var latest = WindowsReleases.StableVersion(item.Value, WindowsReleases.NotesPrefix)!;
                status.Text = latest > version ? $"Notes {latest} is available." : "Notes is up to date.";
                if (latest > version)
                {
                    releaseLink.Content = "View Notes downloads on GitHub";
                    releaseLink.NavigateUri = new Uri($"https://github.com/{WindowsReleases.Repository}/releases/tag/notes-v{latest}");
                    releaseLink.Visibility = Visibility.Visible;
                }
            }
            catch (Exception)
            {
                if (!closing) status.Text = "Couldn’t check GitHub. Try again later.";
            }
            finally { if (!closing) check.IsEnabled = true; }
        };
        panel.Children.Add(new TextBlock { Text = AccountLabel.Text, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = demo ? "Sample notes are cleared when you leave." : Privacy, TextWrapping = TextWrapping.Wrap });
        dialogOpen = true;
        var result = await new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme,
            Title = "Settings", Content = new ScrollViewer { Content = panel, MaxHeight = 430 },
            CloseButtonText = "Done", SecondaryButtonText = demo ? "Leave sample notes" : "Sign out"
        }.ShowAsync();
        updateCheck.Cancel();
        dialogOpen = false;
        if (result != ContentDialogResult.Secondary) return;
        if (!demo)
        {
            if (await Dialog("Sign out on this PC?", $"This removes the app’s sign-in, downloaded notes, pins and {library.Drafts.Count} local drafts. Your iCloud notes stay in iCloud.", "Sign out and clear") != ContentDialogResult.Primary) return;
            await RunAsync(async () =>
            {
                ++selection;
                checkpoint.Stop();
                await EnsureBrowserAsync();
                await browsers[0].CoreWebView2.Profile.ClearBrowsingDataAsync();
                CloseBrowser();
                LocalData.Forget(preferences.LastAccount!);
                preferences.LastAccount = null;
                preferences.EnableWrites = false;
                SavePreferences();
                LeaveLibrary();
            });
        }
        else if (Environment.GetCommandLineArgs().Contains("--demo")) Close();
        else LeaveLibrary();
    }

    private void LeaveLibrary()
    {
        checkpoint.Stop();
        ++selection;
        cloud?.Dispose();
        cloud = null;
        current = null;
        library = new Library();
        demo = fromLibrary = dirty = false;
        Workspace.Visibility = Visibility.Collapsed;
        Welcome.Visibility = Visibility.Visible;
        Alert.IsOpen = false;
        Rows.ItemsSource = null;
        Folders.Children.Clear();
        Workspace.MenuItems.Clear();
        OpenNote(null);
        Root.RequestedTheme = (ElementTheme)preferences.Theme;
    }
}
