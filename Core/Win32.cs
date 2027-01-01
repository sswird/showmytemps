using System.Runtime.InteropServices;
using System.Text;

namespace ShowMyTemps;

static class Win32
{
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int L, T, R, B; }

    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint h, out int pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint h, out Rect r);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int hgt, uint flags);
    [DllImport("user32.dll")] public static extern int GetWindowLong(nint h, int i);
    [DllImport("user32.dll")] public static extern int SetWindowLong(nint h, int i, int v);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint h, StringBuilder s, int n);

    public const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x8000000;
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10;
    public const int WM_HOTKEY = 0x312;

    /// A foreground window that covers its whole monitor (and is not the desktop itself).
    public static bool FullscreenAppRunning()
    {
        nint h = GetForegroundWindow();
        if (h == 0 || !GetWindowRect(h, out var r)) return false;
        var cls = new StringBuilder(64);
        GetClassName(h, cls, 64);
        if (cls.ToString() is "Progman" or "WorkerW") return false;
        var b = System.Windows.Forms.Screen.FromHandle(h).Bounds;
        return r.L <= b.Left && r.T <= b.Top && r.R >= b.Right && r.B >= b.Bottom;
    }
}
