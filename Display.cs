using System.Runtime.InteropServices;
using System.Windows;

namespace WordGlow;

/// <summary>
/// One of the PC's screens. Its places are in pixels, as Windows lays the screens out; Work is what the taskbar leaves of it, and Scale
/// is how many pixels go in one of WPF's units there. Its id is the monitor's own: Windows may number the screens afresh when one is plugged in.
/// </summary>
sealed record Display(string Id, bool Main, Rect Bounds, Rect Work, double Scale)
{
    /// <summary>The screens there are now.</summary>
    public static Display[] All() => [.. System.Windows.Forms.Screen.AllScreens.Select(screen =>
    {
        static Rect Box(System.Drawing.Rectangle box) => new(box.X, box.Y, box.Width, box.Height);
        var monitor = new Device { Size = Marshal.SizeOf<Device>() };
        EnumDisplayDevices(screen.DeviceName, 0, ref monitor, 1);   // EDD_GET_DEVICE_INTERFACE_NAME: its id is then the monitor's, not the model's
        bool known = GetDpiForMonitor(MonitorFromPoint(new() { X = screen.Bounds.X + screen.Bounds.Width / 2, Y = screen.Bounds.Y + screen.Bounds.Height / 2 }, 2), 0, out int dpi, out _) == 0;   // MONITOR_DEFAULTTONEAREST, MDT_EFFECTIVE_DPI
        return new Display(monitor.Id is { Length: > 0 } id ? id : screen.DeviceName, screen.Primary, Box(screen.Bounds), Box(screen.WorkingArea), known ? dpi / 96.0 : 1);
    })];

    /// <summary>The screen with an id, or the main one while that isn't there.</summary>
    public static Display Pick(IReadOnlyList<Display> all, string id) => all.FirstOrDefault(display => display.Id == id) ?? all.FirstOrDefault(display => display.Main) ?? all[0];

    [StructLayout(LayoutKind.Sequential)] struct Spot { public int X, Y; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Device
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public int State;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id, Key;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string screen, int index, ref Device device, int flags);
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(Spot at, int otherwise);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor, int kind, out int x, out int y);
}
