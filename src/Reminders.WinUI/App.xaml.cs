using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.AppNotifications;

namespace Reminders.Windows;

public partial class App : Application
{
    private MainWindow? _window;
    private AppInstance? _instance;
    public App()
    {
        UnhandledException += (_, args) => Services.AppLog.Error("Unhandled UI exception", args.Exception);
        Services.AppLog.Info("Starting Reminders " + typeof(App).Assembly.GetName().Version + " build=" +
            System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(App).Assembly)?.InformationalVersion);
        try
        {
            var language = Services.UiPreferences.LoadLanguage();
            if (Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride != language)
                Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = language;
            InitializeComponent();
        }
        catch (Exception error)
        {
            Services.AppLog.Error("Application resources could not be initialized", error);
            throw;
        }
    }
    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            var arguments = Environment.GetCommandLineArgs();
            if (arguments.Contains("--widget-provider"))
            {
                TodayWidget.StartServer();
                return;
            }
            var isolated = arguments.Any(a => a == "--demo" || a.StartsWith("--preview-") || a == "--test-apple-sign-in")
                || Environment.GetEnvironmentVariable("REMINDERS_DEMO") == "1";
            if (!isolated)
            {
                _instance = AppInstance.FindOrRegisterForKey("RemindersForWindows");
                if (!_instance.IsCurrent)
                {
                    await _instance.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs());
                    Exit();
                    return;
                }
                _instance.Activated += (_, activation) => _window?.DispatcherQueue.TryEnqueue(() =>
                    _window.HandleActivation(activation.Data as AppNotificationActivatedEventArgs));
            }
            _window = new MainWindow();
            if (!isolated)
            {
                _window.RegisterAlerts();
                var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
                _window.StartInTray = activation.Kind == ExtendedActivationKind.StartupTask || arguments.Contains("--startup");
                if (activation.Data is AppNotificationActivatedEventArgs alert) _window.HandleActivation(alert);
            }
#if DEBUG
            if (Environment.GetCommandLineArgs().Contains("--preview-editor", StringComparer.OrdinalIgnoreCase))
                _window.Title = Services.L10n.Get("EditorPreviewWindowTitle");
            if (Environment.GetCommandLineArgs().Contains("--test-apple-sign-in", StringComparer.OrdinalIgnoreCase))
                _window.Title = Services.L10n.Get("SignInTestWindowTitle");
#endif
            _window.Activate();
            Services.AppLog.Info("Main window activated");
        }
        catch (Exception error)
        {
            Services.AppLog.Error("Main window could not be launched", error);
            throw;
        }
    }
}
