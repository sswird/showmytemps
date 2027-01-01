using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace ShowMyTemps;

/// The always-on-top window. Mouse clicks go through it unless moving is allowed.
sealed class OverlayWindow : Window
{
    readonly App _app;
    readonly OverlayView _view = new();
    nint _handle;
    bool _movable, _placing;

    public event Action<int>? Hotkey;

    public OverlayWindow(App app)
    {
        _app = app;
        Title = "ShowMyTemps overlay";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = Focusable = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        Content = _view;
        SizeChanged += (_, _) => Place();
        Closed += (_, _) => _handle = 0;
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        MouseLeftButtonDown += (_, _) => { if (_movable && Mouse.LeftButton == MouseButtonState.Pressed) { DragMove(); RememberPosition(); } };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        var src = HwndSource.FromHwnd(_handle);
        src.CompositionTarget.RenderMode = RenderMode.SoftwareOnly; // leave the graphics card to the game
        src.AddHook((nint _, int msg, nint id, nint _, ref bool _) => { if (msg == Win32.WM_HOTKEY) Hotkey?.Invoke((int)id); return 0; });
        ApplyStyle();
    }

    public nint Handle => _handle;

    public bool Movable
    {
        get => _movable;
        set { _movable = value; ApplyStyle(); }
    }

    void ApplyStyle()
    {
        if (_handle == 0) return;
        int ex = Win32.GetWindowLong(_handle, Win32.GWL_EXSTYLE) | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
        Win32.SetWindowLong(_handle, Win32.GWL_EXSTYLE, _movable ? ex & ~Win32.WS_EX_TRANSPARENT : ex | Win32.WS_EX_TRANSPARENT);
        Cursor = _movable ? Cursors.SizeAll : null;
    }

    public void Refresh()
    {
        if (_handle == 0) return; // while quitting, this window can be gone before the others
        var s = _app.Settings;
        _view.LayoutTransform = new ScaleTransform(s.Scale / 100.0, s.Scale / 100.0);
        _view.Show(s, _app.Last, _app.History, glide: s.Smooth && !Win32.FullscreenAppRunning()); // a game gets the processor to itself
        bool show = s.Shown && (!s.FullscreenOnly || _movable || Win32.FullscreenAppRunning());
        if (show != IsVisible) { if (show) { Show(); Place(); } else Hide(); }
        // other topmost windows can end up above it
        if (show) Win32.SetWindowPos(_handle, -1, 0, 0, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOMOVE | Win32.SWP_NOACTIVATE);
    }

    public void Place()
    {
        if (_handle == 0 || _placing || !Win32.GetWindowRect(_handle, out var r)) return;
        var s = _app.Settings;
        var screen = (Forms.Screen.AllScreens.FirstOrDefault(x => x.DeviceName == s.Monitor) ?? Forms.Screen.PrimaryScreen)?.Bounds;
        if (screen is not { } b) return;
        var (x, y) = Position(b.Left, b.Top, b.Right, b.Bottom, r.R - r.L, r.B - r.T, s);
        _placing = true;
        Win32.SetWindowPos(_handle, 0, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
        _placing = false;
    }

    /// Top-left corner for the saved anchor, kept inside the monitor.
    public static (int X, int Y) Position(int left, int top, int right, int bottom, int w, int h, Settings s)
    {
        int x = s.AnchorRight ? right - s.OffsetX - w : left + s.OffsetX;
        int y = s.AnchorBottom ? bottom - s.OffsetY - h : top + s.OffsetY;
        return (Math.Max(left, Math.Min(x, right - w)), Math.Max(top, Math.Min(y, bottom - h)));
    }

    /// After a drag: measure from the nearest edges, so the overlay grows away from them.
    void RememberPosition()
    {
        if (!Win32.GetWindowRect(_handle, out var r)) return;
        var screen = Forms.Screen.FromHandle(_handle);
        var (s, b) = (_app.Settings, screen.Bounds);
        s.Monitor = screen.DeviceName;
        s.AnchorRight = r.L - b.Left > b.Right - r.R;
        s.AnchorBottom = r.T - b.Top > b.Bottom - r.B;
        s.OffsetX = Math.Max(0, s.AnchorRight ? b.Right - r.R : r.L - b.Left);
        s.OffsetY = Math.Max(0, s.AnchorBottom ? b.Bottom - r.B : r.T - b.Top);
        _app.Changed();
        Place();
    }
}
