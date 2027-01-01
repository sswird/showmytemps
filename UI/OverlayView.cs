using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace ShowMyTemps;

/// Draws the overlay. The real overlay, the live preview and the design thumbnails all use this class.
/// Every design is one method that runs twice: first without a DrawingContext to get the size, then to draw.
sealed partial class OverlayView : FrameworkElement
{
    Settings _s = new();
    Reading _r = new();
    History _h = new();
    Design _design = Designs[0];
    Look _mine = new();
    string _font = "";
    DrawingContext? _dc;
    Brush _fg = Brushes.White, _dim = Brushes.Gray, _track = Brushes.Gray, _tile = Brushes.Gray, _accent = Brushes.White, _bg = Brushes.Black;
    bool _outline;

    static readonly Brush Warm = Frozen(Color.FromRgb(0xFC, 0xB8, 0x3C)), Hot = Frozen(Color.FromRgb(0xFF, 0x5F, 0x57));
    static readonly Brush HeatOk = Frozen(Color.FromRgb(0x5F, 0xC9, 0x8B)), HeatMid = Frozen(Color.FromRgb(0xE8, 0xC2, 0x4A));
    static readonly Pen Outline = FrozenPen(Color.FromArgb(220, 0, 0, 0), 3);
    static readonly Dictionary<(string, bool), Typeface> Faces = [];

    static Typeface Face(string font, bool bold) => Faces.TryGetValue((font, bold), out var f) ? f
        : Faces[(font, bold)] = new(new FontFamily(font), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal);
    static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    static Pen FrozenPen(Color c, double w) { var p = new Pen(Frozen(c), w) { LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }

    /// glide: move from the values on screen to the new ones instead of jumping.
    public void Show(Settings s, Reading r, History h, int? design = null, bool glide = false)
    {
        int index = design ?? s.Design;
        (_s, _h, _design, _mine) = (s, h, Designs[index], s.LookOf(index));
        var back = ColorOf(_mine, _design, "back");
        _fg = Frozen(ColorOf(_mine, _design, "text"));
        _font = _mine.Font.Length > 0 ? _mine.Font : _design.Font;
        (_dim, _track, _tile) = (Fade(_fg, 165), Fade(_fg, 42), Fade(_fg, 15));
        // see-through paper just looks dirty, so light designs stay solid until the slider goes below the default
        int opacity = _mine.Opacity ?? _design.Opacity;
        double solid = back.R + back.G + back.B > 380 ? Math.Min(1, opacity / 85.0) : opacity / 100.0;
        _bg = Frozen(Color.FromArgb((byte)(solid * 255), back.R, back.G, back.B));
        RenderOptions.SetEdgeMode(this, _design.Crisp ? EdgeMode.Aliased : EdgeMode.Unspecified);
        _accent = Frozen(ColorOf(_mine, _design, "accent"));
        _outline = _mine.Outline ?? _design.Outline; // text straight on top of a game needs its own contrast
        if (_outline) _dim = Fade(_fg, 225);

        if (glide && _target.Values.Count > 0)
        {
            (_from, _target, _started) = (_r, r, Environment.TickCount64);
            _timer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, (_, _) => Step(), Dispatcher);
            _timer.Start();
        }
        else
        {
            _timer?.Stop();
            _r = _target = r;
        }
        Redraw();
    }

    Reading _from = new(), _target = new();
    long _started;
    DispatcherTimer? _timer;

    void Step()
    {
        double t = Math.Clamp((Environment.TickCount64 - _started) / 400.0, 0, 1);
        if (t >= 1) _timer!.Stop();
        _r = Blend(_from, _target, (float)(1 - Math.Pow(1 - t, 3)));
        Redraw();
    }

    public static Reading Blend(Reading a, Reading b, float t) => t >= 1 ? b : new()
    {
        CpuName = b.CpuName, GpuName = b.GpuName, VramTotal = b.VramTotal, RamTotal = b.RamTotal, Error = b.Error,
        // the clock must not count through the minutes in between
        Values = b.Values.ToDictionary(p => p.Key, p => p.Key != "sys.time" && a[p.Key] is float from ? from + (p.Value - from) * t : p.Value),
    };

    void Redraw()
    {
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// The color in use for "back", "text", "accent" or a group such as "cpu".
    public static Color ColorOf(Look mine, Design d, string part) => part switch
    {
        "back" => Pick(mine.Back, d.Back),
        "text" => Pick(mine.Text, d.Ink),
        "accent" => mine.Accent == "windows" ? SystemColors.AccentColorLight2 : Pick(mine.Accent, d.Accent),
        _ when mine.Parts.TryGetValue(part, out var own) => Pick(own, "#A9A9A9"),
        _ when mine.Accent.Length > 0 => ColorOf(mine, d, "accent"),
        _ => d.Parts?.TryGetValue(part, out var c) == true ? Parse(c) : GroupColor(part),
    };

    /// The user's color if it is a valid one.
    static Color Pick(string mine, string design)
    {
        try { if (mine.Length > 0) return Parse(mine); } catch (FormatException) { }
        return Parse(design);
    }

    protected override Size MeasureOverride(Size _) { _dc = null; return Draw(); }

    protected override void OnRender(DrawingContext dc)
    {
        _dc = null;
        var size = Draw();
        _dc = dc;
        if (!_design.Bare) Box(new Rect(size), _bg, Radius);
        Draw();
        _dc = null;
    }

    Size Draw()
    {
        var groups = (_s.Order.Count > 0 ? _s.Ordered() : Metrics.All.GroupBy(m => m.Group))
            .Select(g => (g.Key, Items: g.Where(m => _s.Items.Contains(m.Id)).ToList()))
            .Where(g => g.Items.Any(m => _r[m.Id] != null)).ToList();
        if (groups.Count == 0)
        {
            string text = _r.Error ?? (_r.Values.Count == 0 ? Lang.L("Reading sensors…", "Sensörler okunuyor…") : Lang.L("No values to show", "Gösterilecek değer yok"));
            return new Size(24 + Run(12, 17, 0, (text, 12, _dim, false)), 34);
        }
        return _design.Draw(this, groups);
    }

    // ---------- building blocks ----------

    FormattedText Text(string s, double size, Brush b, bool bold) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face(_font, bold), size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    /// Pieces of text on a shared baseline, vertically centered on cy. align: 0 left, 0.5 center, 1 right. Returns the width.
    double Run(double x, double cy, double align, params (string S, double Size, Brush Color, bool Bold)[] parts)
    {
        var t = Array.ConvertAll(parts, p => Text(p.S, p.Size, p.Color, p.Bold));
        double w = t.Sum(p => p.WidthIncludingTrailingWhitespace);
        if (_dc == null) return w;
        x -= w * align;
        double baseline = cy + parts.Max(p => p.Size) * 0.35; // half the height of a capital letter
        foreach (var p in t)
        {
            var at = new Point(x, baseline - p.Baseline);
            if (_outline) _dc.DrawGeometry(null, Outline, p.BuildGeometry(at));
            _dc.DrawText(p, at);
            x += p.WidthIncludingTrailingWhitespace;
        }
        return w;
    }

    /// Tells apart values that would look alike next to each other.
    static string Mark(Metric m) => m.Id switch { "net.down" => "↓ ", "net.up" => "↑ ", "disk.read" => "R ", "disk.write" => "W ", "fps.low" => "1% ", _ => "" };

    double Val(Metric m, double size, double x, double cy, double align, bool bold = false, bool mark = true)
    {
        var (num, unit) = Metrics.Format(m, _r[m.Id], _s.Fahrenheit);
        if (_design.Mono && _s.Heat(m, _r[m.Id]) == 2) unit += " !";
        return Run(x, cy, align, (mark ? Mark(m) : "", Math.Max(9, size * 0.62), _dim, false), (num, size, ValueColor(m), bold), (unit, Math.Max(9, size * 0.62), _dim, false));
    }

    /// Room for the widest value, so nothing moves when 9 becomes 10.
    double Slot(Metric m, double size, bool bold = false)
    {
        var (num, unit) = Metrics.Format(m, m.Wide, _s.Fahrenheit);
        return Text(Mark(m), Math.Max(9, size * 0.62), _fg, false).WidthIncludingTrailingWhitespace + Text(num, size, _fg, bold).WidthIncludingTrailingWhitespace + Text(unit, Math.Max(9, size * 0.62), _fg, false).WidthIncludingTrailingWhitespace;
    }

    Brush ValueColor(Metric m) => _design.Mono ? _fg : _s.Heat(m, _r[m.Id]) switch { 2 => Hot, 1 => Warm, _ => _fg };

    Brush FillColor(Metric m)
    {
        int heat = _s.Heat(m, _r[m.Id]);
        if (heat > 0) return heat == 2 ? Hot : Warm;
        if (!_mine.HeatColors || Metrics.Fraction(m, _r) is not double f) return _mine.Parts.ContainsKey(m.Group) ? Group(m.Group) : _accent;
        return m.Kind == Kind.Temp || f < 0.6 ? HeatOk : f < 0.85 ? HeatMid : Hot;
    }

    void Box(Rect r, Brush b, double radius) => _dc?.DrawRoundedRectangle(b, null, r, radius, radius);

    void Meter(Metric m, double x, double y, double w, double h = 4)
    {
        Box(new Rect(x, y, w, h), _track, h / 2);
        if (Metrics.Fraction(m, _r) is double f and > 0) Box(new Rect(x, y, Math.Max(h, w * f), h), FillColor(m), h / 2);
    }

    double Label(string g, double x, double cy, double align = 0) => Run(x, cy, align, (Title(g), 11, _mine.Parts.ContainsKey(g) ? Group(g) : _dim, true));
    double LabelColumn(List<(string Key, List<Metric> Items)> groups) => groups.Max(g => Text(Title(g.Key), 11, _dim, true).Width) + 12;

    double Radius => _mine.Radius ?? _design.Radius;

    /// The user's own label, the model name if asked for, otherwise "CPU".
    string Title(string g) =>
        _s.Names.TryGetValue(g, out var own) && own.Trim().Length > 0 ? own.Trim() : _s.DeviceNames && DeviceName(g) is { Length: > 0 } model ? model : Metrics.Short(g);

    string DeviceName(string g) => g == "cpu" ? _r.CpuName : g == "gpu" ? _r.GpuName : "";

    static Metric? Load(List<Metric> items) => items.FirstOrDefault(m => m.Kind == Kind.Percent);

    // ---------- designs ----------

    Size Panel(List<(string Key, List<Metric> Items)> groups)
    {
        const double pad = 14;
        double lab = LabelColumn(groups), w = Math.Max(236, pad * 2 + lab + groups.Max(g => g.Items.Skip(1).Take(2).Sum(m => Slot(m, 12) + 16)));
        double y = pad - 4, right = w - pad, left = pad + lab;
        foreach (var (key, items) in groups)
        {
            Label(key, pad, y + 12);
            double main = Val(items[0], 18, right, y + 12, 1, true);
            if (_dc != null && DeviceName(key) is { Length: > 0 } name && name != Title(key))
            {
                var t = Text(name, 11, _dim, false);
                t.MaxTextWidth = Math.Max(1, right - main - 10 - left);
                t.MaxLineCount = 1;
                t.Trimming = TextTrimming.CharacterEllipsis;
                _dc.DrawText(t, new Point(left, y + 12 - t.Height / 2));
            }
            y += 26;
            var load = Load(items);
            if (load != null)
            {
                bool own = load != items[0]; // the percentage is already the big number when it is the main value
                double room = own ? Slot(load, 12) + 8 : 0;
                Meter(load, left, y + 4, right - left - room);
                if (own) Val(load, 12, right, y + 6, 1);
                y += own ? 16 : 12;
            }
            var rest = items.Skip(1).Where(m => m != load).ToList();
            for (int i = 0; i < rest.Count; i++)
            {
                if (i % 2 == 0) { Val(rest[i], 12, left, y + 9, 0); y += 18; }
                else Val(rest[i], 12, right, y - 9, 1);
            }
            y += 6;
        }
        return new Size(w, y + pad - 8);
    }

    Size Widgets(List<(string Key, List<Metric> Items)> groups)
    {
        const double pad = 12, gap = 6;
        double x = 0, h = 70 + 16 * Math.Min(3, groups.Max(g => g.Items.Count - 1));
        foreach (var (key, items) in groups)
        {
            var rest = items.Skip(1).Take(3).ToList();
            double w = Math.Max(96, pad * 2 + Math.Max(Math.Max(Text(Title(key), 11, _dim, true).Width, Slot(items[0], 24, true)), rest.Count == 0 ? 0 : rest.Max(m => Slot(m, 12))));
            Box(new Rect(x, 0, w, h), _bg, Radius);
            Label(key, x + pad, 17);
            Val(items[0], 24, x + pad, 40, 0, true);
            for (int i = 0; i < rest.Count; i++) Val(rest[i], 12, x + pad, 64 + i * 16, 0);
            if ((Load(items) ?? items.FirstOrDefault(m => Metrics.Fraction(m, _r) != null)) is { } f)
                Meter(f, x + pad, h - 7, w - pad * 2, 3);
            x += w + gap;
        }
        return new Size(x - gap, h);
    }

    Size Table(List<(string Key, List<Metric> Items)> groups)
    {
        const double pad = 11, row = 20;
        double lab = LabelColumn(groups), right = 0, y = pad - 3;
        foreach (var (key, items) in groups)
        {
            Label(key, pad, y + row / 2);
            double x = pad + lab;
            foreach (var m in items)
            {
                x += Slot(m, 13);
                Val(m, 13, x, y + row / 2, 1);
                x += 12;
            }
            right = Math.Max(right, x - 12);
            y += row;
        }
        return new Size(right + pad, y + pad - 3);
    }

    Size Strip(List<(string Key, List<Metric> Items)> groups)
    {
        double x = 14;
        foreach (var (key, items) in groups)
        {
            x += Label(key, x, 16) + 8;
            foreach (var m in items)
            {
                x += Slot(m, 13);
                Val(m, 13, x, 16, 1);
                x += 8;
            }
            x += 10;
        }
        return new Size(x - 18 + 14, 32);
    }

    Size Rings(List<(string Key, List<Metric> Items)> groups)
    {
        const double pad = 12, d = 58, cellH = 84;
        var cells = groups.SelectMany(g => g.Items).ToList();
        int cols = Math.Min(4, cells.Count);
        double cellW = Math.Max(70, 10 + cells.Max(m => Math.Max(Text(Caption(m), 10, _dim, false).Width, Metrics.Fraction(m, _r) == null ? Slot(m, 15, true) : 0)));
        for (int i = 0; i < cells.Count; i++)
        {
            var m = cells[i];
            double cx = pad + i % cols * cellW + cellW / 2, top = pad + i / cols * cellH, cy = top + d / 2;
            if (Metrics.Fraction(m, _r) is double f)
            {
                ArcLine(new(cx, cy), d / 2 - 3, -90, 360, Stroke(_track, 5));
                ArcLine(new(cx, cy), d / 2 - 3, -90, 360 * f, Stroke(FillColor(m), 5));
                // inside the ring the unit would not fit beside "18.4"
                var (num, unit) = Metrics.Format(m, _r[m.Id], _s.Fahrenheit);
                Run(cx, cy, 0.5, (num, 15, ValueColor(m), true), (m.Kind == Kind.GB ? "" : unit[..1], 10, _dim, false));
            }
            else Val(m, 15, cx, cy, 0.5, true, mark: false); // named underneath
            Run(cx, top + d + 10, 0.5, (Caption(m), 10, _dim, false));
        }
        return new Size(pad * 2 + cols * cellW, pad * 2 + (cells.Count + cols - 1) / cols * cellH - 6);
    }

    static string Tiny(Metric m) => m.Kind switch
    {
        Kind.Temp => m.Id == "gpu.hotspot" ? Lang.L("hot spot", "s. nokta") : Lang.L("temp", "ısı"),
        Kind.Percent => Lang.L("usage", "yük"),
        Kind.Clock => Lang.L("clock", "hız"),
        Kind.Watt => Lang.L("power", "güç"),
        Kind.GB => Lang.L("used", "dolu"),
        Kind.Rpm => "fan",
        Kind.Time => "",
        _ => m.Id is "disk.read" ? Lang.L("read", "okuma") : m.Id is "disk.write" ? Lang.L("write", "yazma") : m.Id is "net.down" ? "↓" : "↑",
    };

    Size Graphs(List<(string Key, List<Metric> Items)> groups)
    {
        const double pad = 8, h = 46, gap = 5;
        double w = Math.Max(230, groups.Max(g => 130 + Slot(g.Items[0], 20, true))), y = pad;
        foreach (var (key, items) in groups)
        {
            var box = new Rect(pad, y, w - pad * 2, h);
            Box(box, _tile, Math.Min(6, Radius));
            if (_dc != null && items[0].Kind != Kind.Time) Graph(_dc, new Rect(box.X, box.Y + 14, box.Width, h - 14), _h[items[0].Id], items[0], FillColor(items[0]));
            double label = Label(key, box.X + 10, y + 14);
            if (items.Count > 1) Val(items[1], 12, box.X + 18 + label, y + 14, 0);
            Val(items[0], 20, box.Right - 10, y + 17, 1, true);
            y += h + gap;
        }
        return new Size(w, y - gap + pad);
    }

    /// Filled line graph. Percentages use 0-100; everything else zooms to its own range so small changes stay visible.
    public static void Graph(DrawingContext dc, Rect a, IReadOnlyList<float> v, Metric m, Brush b)
    {
        if (v.Count < 2 || a.Width < 2) return;
        double lo = 0, hi = 100;
        if (m.Kind != Kind.Percent)
        {
            (lo, hi) = (v.Min(), v.Max());
            double span = Math.Max(hi - lo, m.Kind == Kind.Temp ? 15 : Math.Max(hi * 0.3, 1)), mid = (lo + hi) / 2;
            (lo, hi) = (mid - span * 0.6, mid + span * 0.6);
        }
        double step = a.Width / (History.Length - 1), x0 = a.Right - (v.Count - 1) * step;
        Point P(int i) => new(x0 + i * step, a.Bottom - Math.Clamp((v[i] - lo) / (hi - lo), 0, 1) * a.Height);
        StreamGeometry Shape(bool area)
        {
            var g = new StreamGeometry();
            using var c = g.Open();
            c.BeginFigure(area ? new Point(x0, a.Bottom) : P(0), area, area);
            for (int i = area ? 0 : 1; i < v.Count; i++) c.LineTo(P(i), true, true);
            if (area) c.LineTo(a.BottomRight, false, false);
            return g;
        }
        dc.PushOpacity(0.18);
        dc.DrawGeometry(b, null, Shape(true));
        dc.Pop();
        dc.DrawGeometry(null, new Pen(b, 1.5) { LineJoin = PenLineJoin.Round }, Shape(false));
    }

    Size Columns(List<(string Key, List<Metric> Items)> groups)
    {
        const double pad = 14, barH = 72;
        double x = pad;
        foreach (var (key, items) in groups)
        {
            double start = x, spare = Math.Max(0, Text(Title(key), 11, _dim, true).Width + 4 - items.Sum(m => Math.Max(36, Slot(m, 13) + 8)));
            x += spare / 2;
            foreach (var m in items)
            {
                double w = Math.Max(36, Slot(m, 13) + 8), cx = x + w / 2;
                Val(m, 13, cx, pad + 5, 0.5);
                if (Metrics.Fraction(m, _r) is double f)
                {
                    Box(new Rect(cx - 5, pad + 18, 10, barH), _track, 5);
                    double fill = Math.Max(10, barH * f);
                    Box(new Rect(cx - 5, pad + 18 + barH - fill, 10, fill), FillColor(m), 5);
                }
                else if (_dc != null && m.Kind != Kind.Time) Graph(_dc, new Rect(x + 4, pad + 18, w - 8, barH), _h[m.Id], m, FillColor(m));
                x += w;
            }
            x += spare / 2;
            Label(key, (start + x) / 2, pad + barH + 32, 0.5);
            x += 8;
        }
        return new Size(x - 8 + pad, pad * 2 + barH + 36);
    }

    Size GameText(List<(string Key, List<Metric> Items)> groups)
    {
        const double row = 21;
        double lab = groups.Max(g => Text(Title(g.Key), 13, _dim, true).Width) + 14, right = 0, y = 4;
        foreach (var (key, items) in groups)
        {
            Run(4, y + row / 2, 0, (Title(key), 13, _mine.Parts.ContainsKey(key) ? Group(key) : _accent, true));
            double x = 4 + lab;
            foreach (var m in items)
            {
                x += Slot(m, 15, true);
                Val(m, 15, x, y + row / 2, 1, true);
                x += 12;
            }
            right = Math.Max(right, x - 12);
            y += row;
        }
        return new Size(right + 4, y + 4);
    }

    Size BigNumbers(List<(string Key, List<Metric> Items)> groups)
    {
        const double pad = 16, gap = 22;
        int cols = Math.Min(3, groups.Count);
        bool sub = groups.Any(g => g.Items.Count > 1);
        double cellW = groups.Max(g => Math.Max(Math.Max(Text(Title(g.Key), 11, _dim, true).Width, Slot(g.Items[0], 36)), g.Items.Skip(1).Take(2).Sum(m => Slot(m, 12) + 8))), cellH = sub ? 84 : 66;
        for (int i = 0; i < groups.Count; i++)
        {
            var (key, items) = groups[i];
            double x = pad + i % cols * (cellW + gap), y = pad + i / cols * cellH;
            Label(key, x, y + 4);
            Val(items[0], 36, x - 2, y + 32, 0);
            foreach (var m in items.Skip(1).Take(2)) { Val(m, 12, x, y + 60, 0); x += Slot(m, 12) + 8; }
        }
        return new Size(pad * 2 + cols * cellW + (cols - 1) * gap, pad * 2 + (groups.Count + cols - 1) / cols * cellH - 16);
    }

    // ---------- sample data: thumbnails, and the preview until the first reading arrives ----------

    public static readonly Reading Sample = new()
    {
        CpuName = "Ryzen 7 7800X3D", GpuName = "RTX 5070", VramTotal = 12, RamTotal = 32,
        Values = new()
        {
            ["fps"] = 144, ["fps.low"] = 112, ["frametime"] = 6.9f, ["cpu.temp"] = 64, ["cpu.load"] = 38, ["cpu.clock"] = 4850, ["cpu.power"] = 61,
            ["gpu.temp"] = 71, ["gpu.load"] = 96, ["gpu.hotspot"] = 82, ["gpu.clock"] = 2805, ["gpu.power"] = 228, ["gpu.vram"] = 7.1f, ["gpu.fan"] = 1480,
            ["ram.load"] = 58, ["ram.used"] = 18.4f, ["disk.temp"] = 46, ["disk.read"] = 13_400_000, ["disk.write"] = 2_100_000,
            ["net.down"] = 1_850_000, ["net.up"] = 142_000, ["sys.time"] = 1290,
        },
    };

    public static readonly History SampleHistory = MakeHistory();
    static History MakeHistory()
    {
        var h = new History();
        for (int i = 0; i < History.Length; i++)
            h.Add(new Reading { Values = Sample.Values.ToDictionary(p => p.Key, p => p.Value * (float)(1 + 0.12 * Math.Sin(i * 0.09 + p.Key.Length) + 0.02 * Math.Sin(i * 1.7))) });
        return h;
    }
}
