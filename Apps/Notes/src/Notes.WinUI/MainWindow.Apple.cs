using System.Net;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Notes.Core;

namespace Notes.Windows;

public sealed partial class MainWindow
{
    private Region region = new(false);
    private CoreWebView2Environment? environment;
    private CoreWebView2ControllerOptions? options;
    private readonly List<WebView2> browsers = [];
    private bool fromLibrary;
    private bool signInPage;
    private bool handoffReady;
    private bool handoffStarted;

    private void CloseBrowser()
    {
        signInPage = handoffReady = handoffStarted = false;
        foreach (var view in browsers.AsEnumerable().Reverse()) view.Close();
        BrowserHost.Children.Clear();
        browsers.Clear();
        environment = null;
        options = null;
    }

    private async Task EnsureBrowserAsync()
    {
        if (browsers.Count > 0) return;
        region = new(RegionPicker.SelectedIndex == 1);
        environment = await CoreWebView2Environment.CreateWithOptionsAsync(null,
            Path.Combine(LocalData.Root, "WebView2"), new CoreWebView2EnvironmentOptions());
        options = environment.CreateCoreWebView2ControllerOptions();
        options.ProfileName = region.China ? "NotesChina" : "NotesGlobal";
        await AddBrowserAsync();
    }

    private async Task<WebView2> AddBrowserAsync()
    {
        var view = new WebView2();
        BrowserHost.Children.Add(view);
        try
        {
            await view.EnsureCoreWebView2Async(environment!, options!);
            if (closing || !BrowserHost.Children.Contains(view)) throw new OperationCanceledException();
            var core = view.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.NavigationStarting += (_, e) =>
            {
                if (!IsApplePage(e.Uri))
                {
                    e.Cancel = true;
                    Warn("Only Apple pages can open here. Open external links in your browser.");
                }
            };
            core.NavigationCompleted += (_, e) =>
            {
                if (!e.IsSuccess && e.WebErrorStatus is not (CoreWebView2WebErrorStatus.OperationCanceled or CoreWebView2WebErrorStatus.ConnectionAborted))
                    Warn("Couldn’t load Apple’s page. Check your connection and choose Reload.");
            };
            core.WebResourceResponseReceived += (_, e) =>
            {
                // Respond only to a successful read in the sign-in view. Never
                // interrupt an intentional visit to Apple's full editor.
                if (closing || !signInPage || handoffStarted || browsers.FirstOrDefault() != view ||
                    !region.IsNotesRead(e.Request.Uri, e.Response.StatusCode)) return;
                handoffReady = true;
                QueueHandoff(view);
            };
            core.NewWindowRequested += async (_, e) =>
            {
                e.Handled = true;
                if (closing || !IsApplePage(e.Uri) || browsers.Count >= 4) return;
                var deferral = e.GetDeferral();
                try
                {
                    var child = await AddBrowserAsync();
                    // Keep window.opener and Apple's verification messages intact.
                    e.NewWindow = child.CoreWebView2;
                    view.Visibility = Visibility.Collapsed;
                }
                catch (Exception) { if (!closing) Warn("Couldn’t open Apple’s verification window."); }
                finally { deferral.Complete(); }
            };
            core.WindowCloseRequested += (_, _) => { if (browsers.LastOrDefault() == view) CloseChild(); };
            browsers.Add(view);
            return view;
        }
        catch
        {
            BrowserHost.Children.Remove(view);
            view.Close();
            throw;
        }
    }

    private bool IsApplePage(string address) => address == "about:blank" ||
        (Uri.TryCreate(address, UriKind.Absolute, out var uri) && region.Allows(uri));

    private bool CloseChild()
    {
        if (browsers.Count < 2) return false;
        var child = browsers[^1];
        browsers.RemoveAt(browsers.Count - 1);
        BrowserHost.Children.Remove(child);
        child.Close();
        browsers[^1].Visibility = Visibility.Visible;
        if (handoffReady) QueueHandoff(browsers[0]);
        return true;
    }

    private void QueueHandoff(WebView2 view)
    {
        // Defer closing WebView2 until after the browser callback returns.
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!closing && !running && signInPage && handoffReady && !handoffStarted
                && browsers.Count == 1 && browsers[0] == view && BrowserPanel.Visibility == Visibility.Visible)
                ContinueInApp();
        });
    }

    private void SignInClick(object sender, RoutedEventArgs e) => ShowApple(true);
    private void WebClick(object sender, RoutedEventArgs e) => ShowApple(false);

    private void UpdateBrowserLabel()
    {
        BrowserLabel.Text = signInPage
            ? $"www.{region.Domain}  ·  Sign in with Apple. Notes will open automatically after verification."
            : $"www.{region.Domain}  ·  iCloud Notes";
        ConnectButton.Content = signInPage ? "Continue in app" : "Return to Notes";
    }

    private async void ShowApple(bool signIn)
    {
        if (demo || running || (dirty && !Persist())) return;
        if (BrowserPanel.Visibility != Visibility.Visible) fromLibrary = InApp;
        signInPage = signIn;
        handoffReady = handoffStarted = false;
        ++selection;
        BrowserPanel.Visibility = Visibility.Visible;
        Welcome.Visibility = Workspace.Visibility = Visibility.Collapsed;
        await RunAsync(async () =>
        {
            await EnsureBrowserAsync();
            UpdateBrowserLabel();
            var id = fromLibrary && current != null && library.Notes.ContainsKey(current) ? current : null;
            var url = region.NotesUrl + (id == null ? "" : "#" + Uri.EscapeDataString(id));
            browsers[0].CoreWebView2.Navigate(url);
        });
        if (handoffReady && browsers.Count != 0) QueueHandoff(browsers[0]);
    }

    private void BrowserBack(object sender, RoutedEventArgs e)
    {
        if (running || CloseChild()) return;
        CloseBrowser();
        Alert.IsOpen = false;
        BrowserPanel.Visibility = Visibility.Collapsed;
        Workspace.Visibility = Show(fromLibrary);
        Welcome.Visibility = Show(!fromLibrary);
        if (fromLibrary)
        {
            if (cloud != null) Refresh();
            else OpenNote(current);
        }
    }

    private void ReloadClick(object sender, RoutedEventArgs e)
    {
        if (running) return;
        if (browsers.Count == 0) { ShowApple(signInPage); return; }
        Alert.IsOpen = false;
        handoffReady = handoffStarted = false;
        UpdateBrowserLabel();
        browsers[^1].CoreWebView2.Reload();
    }

    private void ConnectClick(object sender, RoutedEventArgs e) => ContinueInApp();

    private async void ContinueInApp()
    {
        if (running || closing) return;
        handoffStarted = true;
        BrowserLabel.Text = "Verifying your iCloud session…";
        await RunAsync(() => ConnectAsync(false));
        if (BrowserPanel.Visibility == Visibility.Visible)
        {
            BrowserLabel.Text = "You can keep using iCloud Notes here or retry the connection.";
            ConnectButton.Content = "Try again";
        }
    }

    private async Task ConnectAsync(bool resume)
    {
        await EnsureBrowserAsync();
        var web = browsers[0].CoreWebView2;
        var cookies = new CookieContainer();
        foreach (var item in await web.CookieManager.GetCookiesAsync(""))
        {
            var domain = item.Domain.TrimStart('.');
            if (domain != region.Domain && !domain.EndsWith("." + region.Domain, StringComparison.OrdinalIgnoreCase)) continue;
            try { cookies.Add(new Cookie(item.Name, item.Value, item.Path, item.Domain) { Secure = true, HttpOnly = item.IsHttpOnly }); }
            catch (CookieException) { }
        }
        var candidate = new ICloudClient(region, cookies, web.Settings.UserAgent);
        try
        {
            await candidate.ValidateAsync(lifetime.Token);
            if (preferences.LastAccount != null && preferences.LastAccount != candidate.AccountKey)
                throw new CloudException("This is a different Apple account. Sign out of Notes in Settings before switching.");
            if (!resume) BrowserLabel.Text = "Loading folders and notes…";
            var (folders, notes) = await candidate.ListAsync(lifetime.Token);
            var next = preferences.LastAccount == candidate.AccountKey && (InApp || fromLibrary)
                ? library : LocalData.LoadLibrary(candidate.AccountKey);
            next.Refresh(folders, notes);
            library = next;
        }
        catch
        {
            candidate.Dispose();
            if (resume) CloseBrowser();
            throw;
        }
        cloud?.Dispose();
        cloud = candidate;
        preferences.China = region.China;
        preferences.LastAccount = candidate.AccountKey;
        SavePreferences();
        Persist();
        CloseBrowser();
        if (fromLibrary || resume)
        {
            Workspace.Visibility = Visibility.Visible;
            BrowserPanel.Visibility = Visibility.Collapsed;
            AccountLabel.Text = cloud.Account;
            SyncStatus.Text = "Updated " + DateTime.Now.ToShortTimeString();
            RenderList(true);
        }
        else Enter(cloud.Account, "Updated " + DateTime.Now.ToShortTimeString());
    }

    private void RefreshClick(object sender, RoutedEventArgs e) => Refresh();
    private async void Refresh()
    {
        if (demo) { RenderList(true); return; }
        if (cloud == null) { ShowApple(true); return; }
        await RunAsync(async () =>
        {
            ++selection;
            var (folders, notes) = await cloud.ListAsync(lifetime.Token);
            library.Refresh(folders, notes);
            Persist();
            RenderList(true);
            SyncStatus.Text = "Updated " + DateTime.Now.ToShortTimeString();
        });
    }
}
