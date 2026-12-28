using Microsoft.UI.Xaml;

namespace Notes.Windows;

public partial class App : Application
{
    private Window? window;
    internal static readonly bool IsTest = Environment.GetCommandLineArgs().Contains("--demo")
        && Environment.GetCommandLineArgs().Contains("--smoke");

    internal static void TestLog(string message)
    {
        if (IsTest) File.AppendAllText("smoke-log.txt", message + Environment.NewLine);
    }

    public App()
    {
        TestLog("Initializing application");
        if (IsTest)
        {
            UnhandledException += (_, e) => TestLog(e.Exception.ToString());
            AppDomain.CurrentDomain.UnhandledException += (_, e) => TestLog(e.ExceptionObject.ToString()!);
        }
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        TestLog("Creating window");
        window = new MainWindow();
        TestLog("Activating window");
        window.Activate();
        TestLog("Window activated");
    }
}
