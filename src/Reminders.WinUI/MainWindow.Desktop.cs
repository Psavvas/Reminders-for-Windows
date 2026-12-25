using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Reminders.Windows.Services;

namespace Reminders.Windows;

public sealed partial class MainWindow
{
    private DesktopIntegration? _desktop;
    private QuickAddWindow? _quickWindow;
    internal bool StartInTray { get; set; }
    private int AllDayMinutes => _settings.Property("all_day_minutes").ValueKind == System.Text.Json.JsonValueKind.Number
        ? (int)Math.Clamp(_settings.Number("all_day_minutes"), 0, 1439) : 540;

    private QuickAddShortcut SavedShortcut => QuickAddShortcut.FromSetting(_settings.Text("quick_add_shortcut"));

    private DesktopIntegration GetDesktop() => _desktop ??= new DesktopIntegration(WinRT.Interop.WindowNative.GetWindowHandle(this),
        ShowMainWindow, OpenQuickAdd, () => DispatcherQueue.TryEnqueue(async () =>
        {
            ShowMainWindow();
            if (_dialogOpen || _savingDetail || _quickWindow is not null || !await ConfirmLeaveDetailAsync()) return;
            _allowWindowClose = true;
            Close();
        }));

    private void ConfigureDesktop()
    {
        if (_demo || _sync.IsLocalDemo || _windowClosed || AuthGate.Visibility != Visibility.Collapsed) return;
        try
        {
            var tray = _settings.Flag("tray");
            var quick = _settings.Flag("quick_add");
            if (tray || quick || _desktop is not null)
            {
                var desktop = GetDesktop();
                var registered = desktop.Shortcut.Apply(quick ? SavedShortcut : null);
                desktop.SetTray(tray);
                if (!registered)
                    ShowInfo(L10n.Get("QuickAddOption"), L10n.Format("ShortcutUnavailable", SavedShortcut), InfoBarSeverity.Warning);
                else if (StartInTray && desktop.InTray && !_whatsNewPending && !AppTourActive) AppWindow.Hide();
            }
        }
        catch (Exception error)
        {
            AppLog.Error("Desktop integration failed", error);
            ShowInfo(L10n.Get("DesktopSettings"), L10n.Get("ShellUnavailable"), InfoBarSeverity.Warning);
        }
        finally { StartInTray = false; }
    }

    private int _badgeCount;
    private bool _widgetEnabled;
    private long _desktopGeneration;

    private void SetOverdueBadge(int count)
    {
        if (count == _badgeCount) return;
        try
        {
            TaskbarBadge.Set(WinRT.Interop.WindowNative.GetWindowHandle(this), count);
            _badgeCount = count;
        }
        catch (Exception error) { AppLog.Error("Taskbar badge unavailable", error); }
    }

    private async Task RefreshDesktopAsync()
    {
        if (!_sync.IsRunning || _demo || _sync.IsLocalDemo || _accountBusy || _windowClosed || AuthGate.Visibility != Visibility.Collapsed) return;
        var generation = ++_desktopGeneration;
        var count = _settings.Flag("overdue_badge") ? (await _sync.CallAsync("overdue_count")).Number("count") : 0;
        if (generation != _desktopGeneration) return;
        SetOverdueBadge((int)Math.Min(count, 100));
        var widget = _settings.Flag("widget");
        if (widget || _widgetEnabled) await TodayWidget.RefreshAsync();
        _widgetEnabled = widget;
    }

    private void ResetDesktop()
    {
        _desktopGeneration++;
        _desktop?.Dispose();
        _desktop = null;
        _quickWindow?.Close();
        _actions.Clear();
        SetUndo(null);
        SetOverdueBadge(0);
    }

    private void ShowMainWindow()
    {
        if (_windowClosed) return;
        AppWindow.Show();
        Activate();
        _desktop?.BringForward();
    }
}
