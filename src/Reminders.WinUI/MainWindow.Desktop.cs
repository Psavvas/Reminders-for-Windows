using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Reminders.Windows.Services;
using Windows.Graphics;
using Windows.System;

namespace Reminders.Windows;

public sealed partial class MainWindow
{
    private DesktopIntegration? _desktop;
    private Window? _quickWindow;
    internal bool StartInTray { get; set; }
    private int AllDayMinutes => _settings.Property("all_day_minutes").ValueKind == System.Text.Json.JsonValueKind.Number
        ? (int)Math.Clamp(_settings.Number("all_day_minutes"), 0, 1439) : 540;

    private void ConfigureDesktop()
    {
        if (_demo || _sync.IsLocalDemo || _windowClosed || AuthGate.Visibility != Visibility.Collapsed) return;
        try
        {
            var tray = _settings.Flag("tray");
            var quick = _settings.Flag("quick_add");
            if (tray || quick || _desktop is not null)
            {
                _desktop ??= new DesktopIntegration(WinRT.Interop.WindowNative.GetWindowHandle(this),
                    ShowMainWindow, OpenQuickAdd, () => DispatcherQueue.TryEnqueue(async () =>
                    {
                        ShowMainWindow();
                        if (_dialogOpen || _savingDetail || _quickWindow is not null || !await ConfirmLeaveDetailAsync()) return;
                        _allowWindowClose = true;
                        Close();
                    }));
                _desktop.Configure(tray, quick);
                if (StartInTray && _desktop.InTray && !_whatsNewPending && !AppTourActive) AppWindow.Hide();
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

    private void OpenQuickAdd()
    {
        if (_windowClosed || _accountBusy || AuthGate.Visibility != Visibility.Collapsed || _dialogOpen || AppTourActive)
        {
            ShowMainWindow();
            return;
        }
        if (_quickWindow is not null) { _quickWindow.Activate(); return; }
        var epoch = _accountEpoch;
        var popup = new Window { Title = L10n.Get("NewReminder") };
        var panel = new StackPanel { Spacing = 12, Padding = new Thickness(20), RequestedTheme = Root.RequestedTheme, FlowDirection = Root.FlowDirection };
        var title = new TextBox { PlaceholderText = L10n.Get("NewReminderTitlePlaceholder") };
        AutomationProperties.SetName(title, L10n.Get("TaskTitle"));
        var schedule = new CheckBox { Visibility = Visibility.Collapsed };
        var list = new ComboBox { ItemsSource = OrderedLists(), DisplayMemberPath = "Title", SelectedValuePath = "Id",
            HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(list, L10n.Get("List"));
        list.SelectedValue = _settings.Text("default_list_id");
        if (list.SelectedIndex < 0) list.SelectedIndex = 0;
        var save = new Button { Content = L10n.Get("AddReminder"), Style = (Style)Application.Current.Resources["AccentButtonStyle"],
            HorizontalAlignment = HorizontalAlignment.Right, IsEnabled = false };
        var errorText = new TextBlock { TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(title); panel.Children.Add(schedule); panel.Children.Add(list); panel.Children.Add(save); panel.Children.Add(errorText);
        popup.Content = new ScrollViewer { Content = panel };
        _quickWindow = popup;
        popup.Closed += (_, _) => _quickWindow = null;
        title.TextChanged += (_, _) =>
        {
            var parsed = QuickSchedule.Parse(title.Text, DateTime.Today);
            schedule.Visibility = parsed is null ? Visibility.Collapsed : Visibility.Visible;
            schedule.Tag = parsed;
            schedule.Content = parsed?.Preview;
            schedule.IsChecked = parsed is not null;
            save.IsEnabled = !string.IsNullOrWhiteSpace(title.Text) && list.SelectedValue is string;
        };
        async Task Submit()
        {
            if (!save.IsEnabled || epoch != _accountEpoch || _accountBusy || list.SelectedValue is not string listId) return;
            var parsed = schedule.IsChecked == true ? schedule.Tag as QuickSchedule : null;
            title.IsEnabled = list.IsEnabled = schedule.IsEnabled = save.IsEnabled = false;
            try
            {
                await _sync.CallAsync("create_reminder", new
                {
                    list_id = listId, title = parsed?.Title ?? title.Text.Trim(), all_day = parsed?.Time is null,
                    due_date = parsed is null ? null : FormatDueDate(new DateTimeOffset(parsed.Day), parsed.Time is null, parsed.Time ?? TimeSpan.Zero)
                });
            }
            catch (Exception error) { errorText.Text = L10n.Error(error); title.IsEnabled = list.IsEnabled = schedule.IsEnabled = save.IsEnabled = true; return; }
            if (popup == _quickWindow) popup.Close();
            if (epoch == _accountEpoch && !_windowClosed) await RefreshAllAsync();
        }
        save.Click += async (_, _) => await Submit();
        title.KeyDown += async (_, e) =>
        {
            if (e.Key == VirtualKey.Enter) { e.Handled = true; await Submit(); }
            else if (e.Key == VirtualKey.Escape) popup.Close();
        };
        panel.Loaded += (_, _) => title.Focus(FocusState.Programmatic);
        var scale = Root.XamlRoot.RasterizationScale;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min(area.Width, (int)(470 * scale));
        var height = Math.Min(area.Height, (int)(304 * scale));
        popup.AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        popup.Activate();
    }
}
