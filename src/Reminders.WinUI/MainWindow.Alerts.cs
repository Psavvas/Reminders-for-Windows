using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using Reminders.Windows.Services;
using System.Text.Json;

namespace Reminders.Windows;

public sealed partial class MainWindow
{
    private bool _checkingAlerts, _applyingAction;
    private readonly Queue<(string Action, string Token)> _actions = new();

    internal void RegisterAlerts()
    {
        if (_notificationsRegistered) return;
        try
        {
            var manager = AppNotificationManager.Default;
            manager.NotificationInvoked -= AlertInvoked;
            manager.NotificationInvoked += AlertInvoked;
            manager.Register();
            _notificationsRegistered = true;
        }
        catch (Exception error) { AppLog.Error("Notification registration failed", error); }
    }

    private void AlertInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args) =>
        DispatcherQueue.TryEnqueue(() => HandleActivation(args));

    internal void HandleActivation(AppNotificationActivatedEventArgs? args)
    {
        if (args is not null && args.Arguments.TryGetValue("action", out var action)
            && args.Arguments.TryGetValue("token", out var token) && Guid.TryParseExact(token, "N", out _))
        {
            _actions.Enqueue((action, token));
            _ = DrainActionsAsync();
        }
        else ShowMainWindow();
    }

    private async Task DrainActionsAsync()
    {
        if (_applyingAction || _demo || _windowClosed || _accountBusy || !_sync.IsRunning || AuthGate.Visibility != Visibility.Collapsed) return;
        _applyingAction = true;
        try
        {
            while (_actions.TryDequeue(out var item))
            {
                var result = await _sync.CallAsync("notification_action", new { action = item.Action, token = item.Token });
                if (!result.Flag("applied")) continue;
                if (item.Action == "complete") await RefreshAllAsync();
            }
        }
        catch (Exception error)
        {
            ShowMainWindow();
            ShowInfo(L10n.Get("CouldntCompleteAction"), L10n.Error(error), InfoBarSeverity.Error);
        }
        finally { _applyingAction = false; }
    }

    private async Task CheckNotificationsAsync()
    {
        if (_demo || _accountBusy || _checkingAlerts || AuthGate.Visibility != Visibility.Collapsed || !_settings.Flag("notifications_enabled")) return;
        _checkingAlerts = true;
        var epoch = _accountEpoch;
        try
        {
            RegisterAlerts();
            if (!_notificationsRegistered || AppNotificationManager.Default.Setting != AppNotificationSetting.Enabled) return;
            var plan = await _sync.CallAsync("due_notifications");
            foreach (var toast in plan.GetProperty("toasts").EnumerateArray())
            {
                if (_windowClosed || epoch != _accountEpoch || _accountBusy || AuthGate.Visibility != Visibility.Collapsed
                    || !_settings.Flag("notifications_enabled")) return;
                try
                {
                    var tokens = toast.GetProperty("tokens");
                    var (title, body) = NotificationText(toast);
                    var builder = new AppNotificationBuilder().AddText(title).AddText(body);
                    switch (_settings.Number("sound"))
                    {
                        case 1: builder.SetAudioEvent(AppNotificationSoundEvent.Reminder); break;
                        case 2: builder.SetAudioEvent(AppNotificationSoundEvent.IM); break;
                        case 3: builder.MuteAudio(); break;
                        case 4 when DesktopIntegration.Packaged:
                            builder.SetAudioUri(new Uri("ms-appx:///Assets/Chime.wav"));
                            break;
                    }
                    if (tokens.GetArrayLength() == 1)
                    {
                        var token = tokens[0].GetString()!;
                        void Add(string label, string action) => builder.AddButton(new AppNotificationButton(L10n.Get(label))
                            .AddArgument("action", action).AddArgument("token", token));
                        Add("CompleteAction", "complete");
                        Add("SnoozeAction", "snooze");
                        Add("ReminderSectionTomorrow", "tomorrow");
                    }
                    var notification = builder.BuildNotification();
                    AppNotificationManager.Default.Show(notification);
                    if (notification.Id == 0) { AppLog.Info("Windows did not accept an alert. Will retry."); continue; }
                    await _sync.CallAsync("ack_notification", new { tokens });
                }
                catch (Exception error)
                {
                    AppLog.Info($"Alert submission failed ({error.HResult:X8}). Will retry.");
                }
            }
        }
        catch (Exception error) { AppLog.Error("Notification check failed", error); }
        finally { _checkingAlerts = false; }
    }
}
