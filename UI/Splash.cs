using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace ShowMyTemps;

/// Opening screen: a car's instrument cluster when the key is turned. The lights flicker on, every needle sweeps
/// to the end and back, then settles on this computer's real temperature. Lamps go out as hardware is found.
sealed class SplashWindow : Window
{
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly SplashView _view = new();
    readonly App _app;
    double _end = double.MaxValue;

    public SplashWindow(App app)
    {
        _app = app;
        Title = "ShowMyTemps";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = _view;
        MouseDown += (_, _) => Finish();
        KeyDown += (_, _) => Finish();
        CompositionTarget.Rendering += Frame;
        Closed += (_, _) => CompositionTarget.Rendering -= Frame;
    }

    /// Fade out now (also on a click or key press).
    public void Finish() => _end = Math.Min(_end, _clock.Elapsed.TotalSeconds);

    void Frame(object? sender, EventArgs e)
    {
        double t = _clock.Elapsed.TotalSeconds;
        if (_view.Ready == null && (_app.Last.Values.Count > 1 || _app.Last.Error != null)) _view.Ready = t;
        // normally over after 4 s; slow hardware gets up to 9
        if (t > (_view.Settled ?? 9) + 0.9) Finish();
        if (t > _end + 0.3) { Close(); return; }
        Opacity = Math.Min(1, t / 0.25) * (1 - Math.Clamp((t - _end) / 0.3, 0, 1));
        _view.Show(t, _app.Last, _app.Settings);
    }
}

sealed class SplashView : FrameworkElement
{
    const double W = 640, H = 340, SweepEnd = 2.1;

    double _t;
    Reading _r = new();
    Settings _s = new();

    /// When the first reading arrived, in seconds.
    public double? Ready;
    public double? Settled => Ready is double r ? Math.Max(SweepEnd, r) + 0.9 : null;

    public void Show(double t, Reading r, Settings s) { (_t, _r, _s) = (t, r, s); InvalidateVisual(); }

    protected override Size MeasureOverride(Size _) => new(W, H);

    static double InOut(double x) { x = Math.Clamp(x, 0, 1); return x < 0.5 ? 4 * x * x * x : 1 - Math.Pow(-2 * x + 2, 3) / 2; }

    protected override void OnRender(DrawingContext dc)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var body = new SolidColorBrush(Color.FromRgb(0x0E, 0x0F, 0x11));
        dc.DrawRoundedRectangle(body, new Pen(new SolidColorBrush(Color.FromRgb(0x2B, 0x2D, 0x31)), 1), new(0.5, 0.5, W - 1, H - 1), 16, 16);

        // bulbs never come on cleanly
        double light = _t < 0.3 ? 0.12 : _t < 0.36 ? 0.7 : _t < 0.43 ? 0.25 : _t < 0.5 ? 0.9 : _t < 0.54 ? 0.5 : 1;
        double sweep = InOut((_t - 0.6) / 0.75) * (1 - InOut((_t - 1.4) / 0.7));
        double settle = Ready is double r ? InOut((_t - Math.Max(SweepEnd, r)) / 0.9) : 0;

        void Dial(double x, double y, double radius, string id, string title)
        {
            var m = Metrics.All.First(m => m.Id == id);
            double? f = Metrics.Fraction(m, _r);
            double red = m.Kind == Kind.Temp && _s.Limits.TryGetValue(m.Group, out var l) ? l[1] : 90;
            var (n, u) = Metrics.Format(m, _r[id] * (float)settle, _s.Fahrenheit);
            string name = m.Group == "cpu" ? _r.CpuName : m.Group == "gpu" ? _r.GpuName : _r.RamTotal > 0 ? $"{_r.RamTotal:0} GB" : "";
            dc.PushOpacity(light);
            OverlayView.Dial(dc, new(x, y), radius, 100 * (sweep + (1 - sweep) * settle * (f ?? 0)), red, settle > 0 && f != null ? n + u : "", settle > 0 ? name : "", title, dpi);
            dc.Pop();
        }
        Dial(128, 142, 92, "cpu.temp", "CPU");
        Dial(W - 128, 142, 92, "ram.load", "RAM");
        Dial(W / 2, 146, 124, "gpu.temp", "GPU");

        FormattedText T(string s, double size, string color, FontWeight w) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, w, FontStretches.Normal), size, (Brush)new BrushConverter().ConvertFromString(color)!, dpi);

        dc.PushOpacity(InOut((_t - 0.9) / 0.5));
        dc.DrawText(T("ShowMyTemps", 21, "#F4F2EE", FontWeights.SemiBold), new(26, H - 47));
        string status = _r.Error ?? (Ready == null ? Lang.L("Reading sensors…", "Sensörler okunuyor…") : Lang.L("All set", "Hazır"));
        dc.DrawText(T(status, 12, _r.Error == null ? "#8B8D91" : "#FF6A58", FontWeights.Normal), new(176, H - 38));
        dc.Pop();

        // warning lamps: all lit for the bulb check, then each goes green once its hardware answers
        var lamps = new[] { ("CPU", "cpu.load"), ("GPU", "gpu.temp"), ("RAM", "ram.load"), ("DISK", "disk.temp"), ("NET", "net.down") };
        double lx = W - 26;
        for (int i = lamps.Length - 1; i >= 0; i--)
        {
            var (text, id) = lamps[i];
            bool found = Ready is double at && _r[id] != null && _t > Math.Max(SweepEnd, at) + i * 0.13;
            string color = found ? "#6FD08A" : "#F2A93B";
            var t = T(text, 11, color, FontWeights.SemiBold);
            double w = t.Width + 14;
            dc.PushOpacity(_t < 0.5 ? 0.12 : 1);
            dc.DrawRoundedRectangle(null, new Pen((Brush)new BrushConverter().ConvertFromString(color)!, 1.2), new(lx - w, H - 43, w, 20), 4, 4);
            dc.DrawText(t, new(lx - w + 7, H - 33 - t.Height / 2));
            dc.Pop();
            lx -= w + 6;
        }
    }
}
