using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows.Interop;
using Microsoft.Win32;

namespace WordGlow;

/// <summary>Manages per-user Windows sign-in launch via HKCU\Software\Microsoft\Windows\CurrentVersion\Run.</summary>
static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "WordGlow";

    internal static bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
                return key?.GetValue(ValueName) is string s && s.Length > 0;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
            {
                return false;
            }
        }
    }

    internal static bool Set(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return true;
            }
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;
            key.SetValue(ValueName, $"\"{exe}\" --tray");
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            AppPaths.LogError("Startup.Set", ex);
            return false;
        }
    }
}

/// <summary>Global Windows hotkeys that work even while WordGlow sits in the system tray.</summary>
sealed class Hotkeys : IDisposable
{
    const int WmHotkey = 0x0312;
    const uint ModAlt = 0x0001, ModControl = 0x0002, ModNoRepeat = 0x4000;

    readonly HwndSource _source;
    readonly Dictionary<int, Action> _actions = [];
    readonly List<int> _registered = [];
    bool _disposed;

    internal Hotkeys(Controller app)
    {
        _source = new HwndSource(new HwndSourceParameters("WordGlowHotkeys") { Width = 0, Height = 0, WindowStyle = unchecked((int)0x80000000) });
        _source.AddHook(WndProc);

        Bind(1, 0x4C, () => app.SetEnabled(!app.Enabled));   // Ctrl+Alt+L: toggle overlay
        Bind(2, 0x27, () => Cycle(app, +1));                 // Ctrl+Alt+Right: next style
        Bind(3, 0x25, () => Cycle(app, -1));                 // Ctrl+Alt+Left: previous style
        Bind(4, 0x26, () => app.Nudge(0.1));                 // Ctrl+Alt+Up: lyrics sooner
        Bind(5, 0x28, () => app.Nudge(-0.1));                // Ctrl+Alt+Down: lyrics later
    }

    static void Cycle(Controller app, int step)
    {
        int at = Math.Max(0, Array.IndexOf(Looks.Names, app.Settings.Style));
        int next = (at + step + Looks.Names.Length) % Looks.Names.Length;
        app.Change(app.Settings with { Style = Looks.Names[next] });
    }

    void Bind(int id, uint vk, Action action)
    {
        _actions[id] = action;
        if (RegisterHotKey(_source.Handle, id, ModControl | ModAlt | ModNoRepeat, vk))
            _registered.Add(id);
    }

    nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmHotkey && _actions.TryGetValue(wParam.ToInt32(), out var action))
        {
            action();
            handled = true;
        }
        return 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (int id in _registered) UnregisterHotKey(_source.Handle, id);
        _registered.Clear();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }

    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint hWnd, int id);
}
