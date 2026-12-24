using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.ApplicationModel;

namespace Reminders.Windows.Services;

// Keep all shell resources on the dispatcher that owns the WinUI window.
internal sealed class DesktopIntegration : IDisposable
{
    private const uint TrayMessage = 0x8000 + 42;
    private readonly nint window;
    private readonly SubclassProc callback;
    private readonly Action open, add, quit;
    private readonly uint explorerStarted = RegisterWindowMessage("TaskbarCreated");
    private TrayIcon icon;
    public ShortcutRegistration Shortcut { get; }
    public bool InTray { get; private set; }
    public static bool Packaged
    {
        get => L10n.IsPackaged;
    }

    public DesktopIntegration(nint handle, Action open, Action add, Action quit)
    {
        window = handle;
        Shortcut = new((id, keys) => RegisterHotKey(window, id, keys.Flags, keys.VirtualKey),
            id => UnregisterHotKey(window, id));
        this.open = open;
        this.add = add;
        this.quit = quit;
        callback = OnMessage;
        if (!SetWindowSubclass(window, callback, 42, 0)) throw new Win32Exception();
        icon = new TrayIcon
        {
            Size = (uint)Marshal.SizeOf<TrayIcon>(), Window = window, Id = 1, Flags = 7,
            Message = TrayMessage, Tip = L10n.Get("AppTitle"),
            Icon = LoadImage(0, Path.Combine(AppContext.BaseDirectory, "Assets", "icon-v2.ico"), 1, 20, 20, 0x10)
        };
    }

    public void SetTray(bool tray)
    {
        if (tray != InTray)
        {
            if (tray && (icon.Icon == 0 || !Shell_NotifyIcon(0, ref icon))) throw new Win32Exception();
            if (!tray) Shell_NotifyIcon(2, ref icon);
            InTray = tray;
        }
    }

    public void BringForward() => BringForward(window);

    internal static bool BringForward(nint handle)
    {
        ShowWindow(handle, IsIconic(handle) ? 9 : 5);
        return GetForegroundWindow() == handle || SetForegroundWindow(handle);
    }

    internal static bool IsForeground(nint handle) => GetForegroundWindow() == handle;

    private nint OnMessage(nint hwnd, uint message, nuint wParam, nint lParam, nuint id, nuint data)
    {
        try
        {
            if (message == 0x312 && Shortcut.Handles(wParam)) { add(); return 0; }
            if (message == explorerStarted && InTray && !Shell_NotifyIcon(0, ref icon))
            {
                InTray = false;
                open();
            }
            if (message == TrayMessage)
            {
                if (lParam == 0x202) open();
                if (lParam == 0x205) ShowMenu();
                return 0;
            }
        }
        catch (Exception error) { AppLog.Error("Shell action failed", error); }
        return DefSubclassProc(hwnd, message, wParam, lParam);
    }

    private void ShowMenu()
    {
        var menu = CreatePopupMenu();
        if (menu == 0) { open(); return; }
        try
        {
            AppendMenu(menu, 0, 1, L10n.Get("AppTitle"));
            AppendMenu(menu, 0, 2, L10n.Get("NewReminder"));
            AppendMenu(menu, 0, 3, L10n.Get("ExitApp"));
            GetCursorPos(out var point);
            SetForegroundWindow(window);
            switch (TrackPopupMenu(menu, 0x102, point.X, point.Y, 0, window, 0))
            {
                case 1: open(); break;
                case 2: add(); break;
                case 3: quit(); break;
            }
        }
        finally { DestroyMenu(menu); }
    }

    public void Dispose()
    {
        Shortcut.Apply(null);
        SetTray(false);
        RemoveWindowSubclass(window, callback, 42);
        if (icon.Icon != 0) DestroyIcon(icon.Icon);
    }

    private const string StartupName = "RemindersForWindows";
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static string StartupCommand => $"\"{Environment.ProcessPath}\" --startup";

    public static async Task<bool> StartupEnabledAsync()
    {
        if (Packaged) return (await StartupTask.GetAsync(StartupName)).State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
        using var key = Registry.CurrentUser.OpenSubKey(RunPath);
        return key?.GetValue(StartupName) as string == StartupCommand;
    }

    public static async Task SetStartupAsync(bool enable)
    {
        if (Packaged)
        {
            var task = await StartupTask.GetAsync(StartupName);
            if (!enable) task.Disable();
            else await task.RequestEnableAsync();
            if (await StartupEnabledAsync() != enable) throw new InvalidOperationException(L10n.Get("StartupBlocked"));
            return;
        }
        using var key = Registry.CurrentUser.CreateSubKey(RunPath);
        if (enable) key.SetValue(StartupName, StartupCommand);
        else if (key.GetValue(StartupName) as string == StartupCommand) key.DeleteValue(StartupName, false);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TrayIcon
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Message;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string? Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string? Title;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }
    private delegate nint SubclassProc(nint hwnd, uint message, nuint wParam, nint lParam, nuint id, nuint data);
    [DllImport("comctl32")] private static extern bool SetWindowSubclass(nint window, SubclassProc proc, nuint id, nuint data);
    [DllImport("comctl32")] private static extern bool RemoveWindowSubclass(nint window, SubclassProc proc, nuint id);
    [DllImport("comctl32")] private static extern nint DefSubclassProc(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("shell32", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(uint operation, ref TrayIcon icon);
    [DllImport("user32", SetLastError = true)] private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32")] private static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint LoadImage(nint instance, string path, uint type, int width, int height, uint flags);
    [DllImport("user32")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] private static extern nint CreatePopupMenu();
    [DllImport("user32")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(nint menu, uint flags, nuint id, string title);
    [DllImport("user32")] private static extern int TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint hwnd, nint rect);
    [DllImport("user32")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32")] private static extern nint GetForegroundWindow();
    [DllImport("user32")] private static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32")] private static extern bool IsIconic(nint hwnd);
}
