using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Groups = System.Collections.Generic.List<(string Key, System.Collections.Generic.List<ShowMyTemps.Metric> Items)>;

namespace ShowMyTemps;

/// One overlay look: how it is laid out plus its own colors and typeface.
sealed record Design(string En, string Tr, string Family, Func<OverlayView, Groups, Size> Draw)
{
    public string Back = "#1C1D1F", Ink = "#F4F2EE", Accent = "#FF9A3D", Font = "Segoe UI Variable Text, Segoe UI";
    /// Draws its own background, or none at all.
    public bool Bare;
    /// Printed in a single ink: hot values get a "!" instead of turning red.
    public bool Mono;
    public bool Outline;
    /// Made of square pixels: no smoothing, or hairlines show between them.
    public bool Crisp;
    public double Radius = 8;
    public int Opacity = 85;
    public Dictionary<string, string>? Parts;
    public string Name => Lang.L(En, Tr);
}

sealed partial class OverlayView
{
    const string Din = "Bahnschrift, Segoe UI", Code = "Cascadia Mono, Consolas", Hand = "Segoe Print, Ink Free";

    /// The position in this list is what settings store, so new designs go at the end.
    public static readonly Design[] Designs =
    [
        new("Panel", "Panel", "clean", (v, g) => v.Panel(g)),
        new("Widgets", "Bileşenler", "clean", (v, g) => v.Widgets(g)) { Bare = true, Accent = "#5BB8F0" },
        new("Table", "Tablo", "clean", (v, g) => v.Table(g)),
        new("Bar", "Şerit", "clean", (v, g) => v.Strip(g)),
        new("Rings", "Halkalar", "gauge", (v, g) => v.Rings(g)) { Accent = "#58C4A7" },
        new("Graphs", "Grafikler", "gauge", (v, g) => v.Graphs(g)) { Accent = "#5BB8F0" },
        new("Columns", "Sütunlar", "gauge", (v, g) => v.Columns(g)) { Accent = "#F2C14E" },
        new("In-game text", "Oyun içi yazı", "clean", (v, g) => v.GameText(g)) { Bare = true, Outline = true },
        new("Big numbers", "Büyük sayılar", "clean", (v, g) => v.BigNumbers(g)),
        new("Dashboard", "Araba göstergesi", "gauge", (v, g) => v.Dials(g)) { Back = "#101113", Accent = "#FF5A36", Font = Din, Radius = 14 },
        new("Pocket LCD", "Cep saati", "retro", (v, g) => v.Lcd(g)) { Back = "#A8B59A", Ink = "#1D2A1C", Accent = "#1D2A1C", Font = Din, Mono = true, Bare = true },
        new("Terminal", "Terminal", "retro", (v, g) => v.Terminal(g)) { Back = "#0B0F0B", Ink = "#9CE29A", Accent = "#9CE29A", Font = Code, Radius = 2 },
        new("Receipt", "Fiş", "paper", (v, g) => v.Receipt(g)) { Back = "#F7F3E8", Ink = "#26231E", Accent = "#26231E", Font = Code, Mono = true, Bare = true },
        new("Flip board", "Yaprak saat", "retro", (v, g) => v.Flip(g)) { Back = "#17181A", Font = Din },
        new("Metro map", "Metro haritası", "paper", (v, g) => v.Metro(g)) { Back = "#F4F4F0", Ink = "#1B1B1B", Accent = "#1B1B1B", Font = Din },
        new("Thermometers", "Termometreler", "gauge", (v, g) => v.Thermometers(g)) { Back = "#F1EDE4", Ink = "#2B2A28", Accent = "#D9382B" },
        new("Side dock", "Kenar sütunu", "clean", (v, g) => v.Dock(g)) { Radius = 18 },
        new("Glow tubes", "Lambalı saat", "retro", (v, g) => v.Tubes(g)) { Back = "#17110D", Ink = "#FFB27A", Accent = "#FF7A2E", Font = "Bahnschrift Light, Segoe UI" },
        new("Blueprint", "Teknik çizim", "paper", (v, g) => v.Blueprint(g)) { Back = "#1D4F91", Ink = "#EAF2FF", Accent = "#EAF2FF", Font = Din, Mono = true, Bare = true },
        new("Sticky note", "Yapışkan not", "paper", (v, g) => v.Note(g)) { Back = "#FBE27A", Ink = "#3A3320", Accent = "#C2372B", Font = Hand, Bare = true },
        new("Bedside monitor", "Hasta monitörü", "gauge", (v, g) => v.Monitor(g)) { Back = "#050807", Font = Din, Radius = 4 },
        new("Level meter", "Ses seviyesi", "gauge", (v, g) => v.Levels(g)) { Back = "#151515", Accent = "#7BD66B", Font = Din, Radius = 4 },
        new("Scoreboard", "Skor tabelası", "play", (v, g) => v.Scoreboard(g)) { Back = "#14202E", Accent = "#E8452C", Font = Din, Bare = true },
        new("8-bit", "8-bit", "play", (v, g) => v.Pixels(g)) { Back = "#10101C", Accent = "#F05A5A", Bare = true, Crisp = true },
        new("Fighter HUD", "Savaş uçağı", "play", (v, g) => v.Hud(g)) { Ink = "#7CFF9B", Accent = "#7CFF9B", Font = Din, Bare = true, Outline = true },
        new("Radar chart", "Radar", "gauge", (v, g) => v.Radar(g)) { Accent = "#F2C14E" },
        new("Capsule", "Kapsül", "clean", (v, g) => v.Capsule(g)) { Back = "#000000", Accent = "#F4F2EE", Radius = 22 },
        new("Label maker", "Etiket makinesi", "paper", (v, g) => v.Labels(g)) { Font = Din, Bare = true },
        new("In words", "Cümleyle", "play", (v, g) => v.Words(g)) { Back = "#FFFFFF", Ink = "#222222", Accent = "#222222", Font = "Georgia", Radius = 4 },
        new("Nested arcs", "İç içe yaylar", "gauge", (v, g) => v.Arcs(g)) { Back = "#14161A" },
        new("Classic", "Klasik", "clean", (v, g) => v.Classic(g))
        {
            Back = "#000000", Ink = "#FF8B1F", Accent = "#FF8B1F", Font = Code, Radius = 0, Opacity = 45,
            Parts = new() { ["gpu"] = "#2BB673", ["cpu"] = "#2D9CE8", ["ram"] = "#2D9CE8", ["fps"] = "#E39A9A", ["disk"] = "#C7A5E8", ["net"] = "#E8D06A", ["sys"] = "#CFCFCF" },
        },
    ];

    /// Order on screen: a mix of families first, then whatever is left.
    public static readonly int[] Order = [.. new[] { 30, 9, 12, 10, 0, 20, 24, 17, 14, 26, 19, 23, 13, 5, 18, 15, 22, 7, 27, 25, 11, 16, 28 }.Union(Enumerable.Range(0, Designs.Length))];

    public static (string Key, string Name)[] Families =>
    [
        ("", Lang.L("All", "Hepsi")), ("clean", Lang.L("Clean", "Sade")), ("gauge", Lang.L("Gauges", "Göstergeler")),
        ("retro", "Retro"), ("paper", Lang.L("Paper", "Kâğıt")), ("play", Lang.L("Playful", "Eğlenceli")),
    ];

    static Color GroupColor(string g) => Parse(g switch
    {
        "fps" => "#F2C14E", "cpu" => "#4FA8E8", "gpu" => "#6CC070", "ram" => "#B48CE0", "disk" => "#E8894F", "net" => "#4FC7BC", _ => "#A9A9A9",
    });

    static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    static Brush Of(string hex) => Frozen(Parse(hex));
    static Brush Fade(Brush b, byte a) { var c = ((SolidColorBrush)b).Color; return Frozen(Color.FromArgb(a, c.R, c.G, c.B)); }
    static Pen Stroke(Brush b, double w, bool round = true) => new(b, w) { LineJoin = PenLineJoin.Round, StartLineCap = round ? PenLineCap.Round : PenLineCap.Flat, EndLineCap = round ? PenLineCap.Round : PenLineCap.Flat };

    void Line(double x1, double y1, double x2, double y2, Brush b, double w = 1, bool round = false) => _dc?.DrawLine(Stroke(b, w, round), new(x1, y1), new(x2, y2));

    void Shape(Brush? fill, Pen? pen, bool closed, params Point[] p)
    {
        if (_dc == null) return;
        var g = new StreamGeometry();
        using (var c = g.Open()) { c.BeginFigure(p[0], true, closed); c.PolyLineTo(p[1..], true, true); }
        _dc.DrawGeometry(fill, pen, g);
    }

    static Point At(Point c, double r, double degrees) => new(c.X + r * Math.Cos(degrees * Math.PI / 180), c.Y + r * Math.Sin(degrees * Math.PI / 180));

    void ArcLine(Point c, double r, double from, double sweep, Pen pen)
    {
        if (_dc == null || sweep <= 0.1) return;
        sweep = Math.Min(sweep, 359.9); // a full circle would start and end on the same point and vanish
        var g = new StreamGeometry();
        using (var x = g.Open())
        {
            x.BeginFigure(At(c, r, from), false, false);
            x.ArcTo(At(c, r, from + sweep), new(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, false);
        }
        _dc.DrawGeometry(null, pen, g);
    }

    /// "CPU temp", "Frame time": a short name that makes sense on its own.
    string Caption(Metric m) => m.Group == "fps" ? m.Name : $"{Title(m.Group)} {Tiny(m)}".TrimEnd();

    (string Num, string Unit) Parts(Metric m) => Metrics.Format(m, _r[m.Id], _s.Fahrenheit);
    Brush Group(string g) => Frozen(ColorOf(_mine, _design, g));

    // ---------- instruments ----------

    /// Round car-style instrument, 0-100. Also used by the opening screen and the overview page.
    public static void Dial(DrawingContext dc, Point c, double r, double value, double redFrom, string big, string small, string title, double dpi)
    {
        const double start = 135, sweep = 270;
        double A(double v) => start + sweep * Math.Clamp(v, 0, 100) / 100;
        FormattedText T(string s, double size, string color, bool bold) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face(Din, bold), size, Of(color), dpi);
        void Mid(string s, double size, string color, bool bold, Point at) { var t = T(s, size, color, bold); dc.DrawText(t, new(at.X - t.Width / 2, at.Y - t.Height / 2)); }

        dc.DrawEllipse(Of("#17181A"), new Pen(Of("#3A3C40"), Math.Max(1, r * 0.03)), c, r, r);
        var red = new StreamGeometry();
        using (var x = red.Open())
        {
            x.BeginFigure(At(c, r * 0.88, A(redFrom)), false, false);
            x.ArcTo(At(c, r * 0.88, A(100)), new(r * 0.88, r * 0.88), 0, false, SweepDirection.Clockwise, true, false);
        }
        dc.DrawGeometry(null, new Pen(Of("#D33A2C"), r * 0.05), red);
        for (int i = 0; i <= 50; i++)
        {
            bool major = i % 10 == 0, mid = i % 5 == 0;
            if (!mid && r < 50) continue; // small dials would turn into a grey ring
            double v = i * 2, a = A(v);
            dc.DrawLine(new Pen(Of(v >= redFrom ? "#FF6A58" : major ? "#F4F2EE" : "#8B8D91"), major ? r * 0.028 : r * 0.014), At(c, r * 0.9, a), At(c, r * (major ? 0.76 : mid ? 0.81 : 0.85), a));
            if (major) Mid(v.ToString("0"), r * 0.13, v >= redFrom ? "#FF6A58" : "#C9CACC", false, At(c, r * 0.62, a));
        }
        Mid(title, r * 0.13, "#9A9CA0", true, new(c.X, c.Y + r * 0.29)); // below the hub, where only the short end of the needle passes
        Mid(big, r * 0.26, "#F4F2EE", true, new(c.X, c.Y + r * 0.54));
        Mid(small, r * 0.13, "#9A9CA0", false, new(c.X, c.Y + r * 0.74));

        double n = A(value);
        var needle = new StreamGeometry();
        using (var x = needle.Open())
        {
            x.BeginFigure(At(c, r * 0.82, n), true, true);
            x.PolyLineTo([At(c, r * 0.045, n + 90), At(c, r * 0.18, n + 180), At(c, r * 0.045, n - 90)], true, true);
        }
        dc.DrawGeometry(Of("#FF5A36"), null, needle);
        dc.DrawEllipse(Of("#2A2C30"), new Pen(Of("#4A4D52"), 1), c, r * 0.1, r * 0.1);
    }

    Size Dials(Groups groups)
    {
        const double pad = 12, r = 62;
        var dials = groups.Where(g => g.Items.Any(m => Metrics.Fraction(m, _r) != null)).ToList();
        var rest = groups.Except(dials).SelectMany(g => g.Items).ToList();
        double x = pad;
        foreach (var (key, items) in dials)
        {
            var m = items.First(m => Metrics.Fraction(m, _r) != null);
            var (n, u) = Parts(m);
            string small = string.Join("  ", items.Where(i => i != m).Take(2).Select(i => { var (a, b) = Parts(i); return a + b; }));
            double red = m.Kind == Kind.Temp && _s.Limits.TryGetValue(key, out var l) ? l[1] : 90;
            if (_dc != null) Dial(_dc, new(x + r, pad + r), r, 100 * Metrics.Fraction(m, _r)!.Value, red, n + u.Trim(), small, Title(key), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            x += r * 2 + 8;
        }
        double w = x - 8 + pad, h = dials.Count > 0 ? pad * 2 + r * 2 : pad;
        if (rest.Count > 0)
        {
            double need = rest.Sum(m => Slot(m, 15, true) + 18) + groups.Except(dials).Sum(g => Text(Title(g.Key), 11, _dim, true).Width + 6) - 18, tx = pad;
            w = Math.Max(w, need + pad * 2);
            tx = (w - need) / 2;
            foreach (var (key, items) in groups.Except(dials))
            {
                tx += Label(key, tx, h + 4) + 6;
                foreach (var m in items) { Val(m, 15, tx, h + 4, 0, true); tx += Slot(m, 15, true) + 18; }
            }
            h += 24;
        }
        return new(w, h);
    }

    Size Thermometers(Groups groups)
    {
        const double pad = 16, tube = 96;
        var temps = groups.SelectMany(g => g.Items).Where(m => m.Kind == Kind.Temp).ToList();
        double cell = Math.Max(62, temps.Select(m => Text(Title(m.Group), 11, _fg, true).Width + 14).DefaultIfEmpty(0).Max());
        var rest = groups.SelectMany(g => g.Items).Where(m => m.Kind != Kind.Temp).ToList();
        double x = pad;
        foreach (var m in temps)
        {
            double cx = x + 14 + (cell - 62) / 2, bottom = pad + tube + 8, f = Metrics.Fraction(m, _r) ?? 0;
            Brush mercury = _s.Heat(m, _r[m.Id]) == 1 ? Of("#E08A1E") : _accent;
            Box(new(cx - 7, pad, 14, tube + 8), Of("#FFFFFF"), 7);
            _dc?.DrawRoundedRectangle(null, Stroke(_dim, 1.2), new(cx - 7, pad, 14, tube + 8), 7, 7);
            _dc?.DrawEllipse(mercury, Stroke(_dim, 1.2), new(cx, bottom + 4), 12, 12);
            Box(new(cx - 3, pad + 6 + (tube - 6) * (1 - f), 6, (tube - 6) * f + 8), mercury, 3);
            for (int i = 0; i <= 10; i++) Line(cx + 9, pad + 6 + (tube - 6) * i / 10, cx + (i % 5 == 0 ? 17 : 13), pad + 6 + (tube - 6) * i / 10, _dim);
            Run(cx, bottom + 30, 0.5, (Title(m.Group), 11, _fg, true));
            Val(m, 15, cx, bottom + 46, 0.5, true);
            x += cell;
        }
        double w = temps.Count > 0 ? x - 12 : pad, y = pad + 8;
        if (rest.Count > 0)
        {
            double name = rest.Max(m => Text(Caption(m), 12, _dim, false).Width), val = rest.Max(m => Slot(m, 13, true)), left = w + 6;
            foreach (var m in rest)
            {
                Run(left, y, 0, (Caption(m), 12, _dim, false));
                Val(m, 13, left + name + 14 + val, y, 1, true, mark: false);
                y += 20;
            }
            w = left + name + 14 + val + pad - 6;
        }
        return new(w + 6, Math.Max(y, temps.Count > 0 ? pad + tube + 66 : 0) + 8);
    }

    Size Monitor(Groups groups)
    {
        const double row = 50;
        double side = Math.Max(104, groups.Max(g => Text(Title(g.Key), 11, _fg, true).Width + g.Items.Skip(1).Take(2).Select(m => Slot(m, 13)).DefaultIfEmpty(0).Max()) + 22), w = 226 + side;
        double y = 6;
        for (double gx = 0; gx <= w; gx += 15) Line(gx, 0, gx, 12 + groups.Count * row, Of("#0F2A1C"));
        for (double gy = 0; gy <= 12 + groups.Count * row; gy += 15) Line(0, gy, w, gy, Of("#0F2A1C"));
        foreach (var (key, items) in groups)
        {
            var ink = Group(key);
            var m = items[0];
            if (_dc != null && _h[m.Id] is { Count: > 1 } v)
            {
                // beats: the history decides how high each spike goes, the spike shape makes it read as a pulse
                double max = Math.Max(1, v.Max());
                var pts = new List<Point>();
                int beats = 11;
                for (int i = 0; i < beats; i++)
                {
                    double bx = 8 + i * 19.0, mid = y + row * 0.62, up = row * 0.5 * v[(v.Count - 1) * i / (beats - 1)] / max;
                    pts.AddRange([new(bx, mid), new(bx + 6, mid), new(bx + 8, mid + 4), new(bx + 10.5, mid - up), new(bx + 13, mid + 7), new(bx + 15, mid)]);
                }
                Shape(null, Stroke(ink, 1.6), false, [.. pts]);
            }
            Run(w - side, y + 11, 0, (Title(key), 11, ink, true));
            var (n, u) = Parts(m);
            Run(w - side, y + 31, 0, (n, 26, _s.Heat(m, _r[m.Id]) == 2 ? Hot : ink, true), (u, 11, Fade(ink, 170), false));
            for (int i = 1; i < Math.Min(3, items.Count); i++) { var (a, b) = Parts(items[i]); Run(w - 8, y + 11 + (i - 1) * 18, 1, (a, 13, ink, false), (b, 9, Fade(ink, 170), false)); }
            y += row;
        }
        return new(w, y + 6);
    }

    Size Levels(Groups groups)
    {
        const double pad = 14, cell = 34, seg = 5, gap = 2;
        const int count = 14;
        double x = pad, top = pad + 14;
        foreach (var (key, items) in groups)
        {
            double start = x, spare = Math.Max(0, Text(Title(key), 11, _dim, true).Width + 4 - items.Sum(m => Math.Max(cell, Slot(m, 12) + 8)));
            x += spare / 2;
            foreach (var m in items)
            {
                double w = Math.Max(cell, Slot(m, 12) + 8);
                Val(m, 12, x + w / 2, pad, 0.5);
                double f = Metrics.Fraction(m, _r) ?? (_h[m.Id] is { Count: > 0 } v && v.Max() > 0 ? (_r[m.Id] ?? 0) / v.Max() : 0);
                int lit = (int)Math.Round(f * count);
                for (int i = 0; i < count; i++)
                {
                    Brush on = i >= count - 2 ? Of("#FF4B3A") : i >= count - 5 ? Of("#F2C14E") : _accent;
                    Box(new(x + w / 2 - 9, top + (count - 1 - i) * (seg + gap), 18, seg), i < lit ? on : Fade(on, 34), 1);
                }
                x += w;
            }
            x += spare / 2;
            Label(key, (start + x) / 2, top + count * (seg + gap) + 10, 0.5);
            x += 8;
        }
        return new(x - 8 + pad, top + count * (seg + gap) + 26);
    }

    Size Radar(Groups groups)
    {
        var axes = groups.SelectMany(g => g.Items).Where(m => Metrics.Fraction(m, _r) != null).Take(8).ToList();
        if (axes.Count < 3) return Panel(groups); // needs a surface to draw
        const double r = 70;
        double w = Math.Max(280, 2 * (r + 24 + axes.Max(m => Text(Caption(m), 10, _dim, false).Width)));
        var c = new Point(w / 2, 110);
        double A(int i) => -90 + 360.0 * i / axes.Count;
        for (int ring = 1; ring <= 4; ring++) Shape(ring == 4 ? _tile : null, Stroke(_track, 1), true, [.. axes.Select((_, i) => At(c, r * ring / 4, A(i)))]);
        var pts = axes.Select((m, i) => At(c, Math.Max(3, r * Metrics.Fraction(m, _r)!.Value), A(i))).ToArray();
        Shape(Fade(_accent, 70), Stroke(_accent, 2), true, pts);
        for (int i = 0; i < axes.Count; i++)
        {
            Line(c.X, c.Y, At(c, r, A(i)).X, At(c, r, A(i)).Y, _track);
            _dc?.DrawEllipse(ValueColor(axes[i]) == _fg ? _accent : ValueColor(axes[i]), null, pts[i], 3, 3);
            var p = At(c, r + 14, A(i));
            double side = Math.Abs(p.X - c.X) < 8 ? 0.5 : p.X < c.X ? 1 : 0, dy = p.Y < c.Y - r ? -4 : p.Y > c.Y + r * 0.9 ? 6 : 0;
            Run(p.X, p.Y - 6 + dy, side, (Caption(axes[i]), 10, _dim, false));
            Val(axes[i], 12, p.X, p.Y + 7 + dy, side, true);
        }
        double y = c.Y + r + 42, x = 14;
        var rest = groups.SelectMany(g => g.Items).Where(m => Metrics.Fraction(m, _r) == null).ToList();
        foreach (var m in rest)
        {
            double name = Text(Caption(m), 11, _dim, false).Width + 5, need = name + Slot(m, 12, true);
            if (x > 14 && x + need > w - 10) { x = 14; y += 18; }
            Run(x, y, 0, (Caption(m), 11, _dim, false));
            Val(m, 12, x + name, y, 0, true, mark: false);
            x += need + 14;
        }
        return new(w, rest.Count > 0 ? y + 16 : y - 10);
    }

    Size Arcs(Groups groups)
    {
        const double r = 62, pad = 14;
        var arcs = groups.Where(g => g.Items.Any(m => Metrics.Fraction(m, _r) != null)).Take(4).ToList();
        var c = new Point(pad + r, Math.Max(pad + r, groups.Count * 13 + pad - 4));
        for (int i = 0; i < arcs.Count; i++)
        {
            var m = arcs[i].Items.First(m => Metrics.Fraction(m, _r) != null);
            double rr = r - 5 - i * 13;
            var ink = _s.Heat(m, _r[m.Id]) == 2 ? Hot : Group(arcs[i].Key);
            ArcLine(c, rr, -90, 270, Stroke(Fade(ink, 45), 9));
            ArcLine(c, rr, -90, 270 * Metrics.Fraction(m, _r)!.Value, Stroke(ink, 9));
        }
        double x = pad * 2 + r * 2, y = c.Y - (groups.Count - 1) * 13, w = x;
        foreach (var (key, items) in groups)
        {
            _dc?.DrawEllipse(Group(key), null, new(x + 4, y), 4, 4);
            double tx = x + 16 + Math.Max(Label(key, x + 16, y), LabelColumn(groups) - 12) + 8;
            foreach (var m in items.Take(3)) { Val(m, 14, tx, y, 0, m == items[0]); tx += Slot(m, 14, m == items[0]) + 8; }
            w = Math.Max(w, tx);
            y += 26;
        }
        return new(w + pad - 8, c.Y * 2);
    }

    // ---------- retro ----------

    /// Seven-segment number, right-aligned in the given number of cells; unlit segments stay faintly visible. Returns the width.
    double Segments(string num, int cells, double x, double y, double h, Brush on, Brush off)
    {
        double w = h * 0.54, gap = h * 0.17, t = h * 0.13, x0 = x;
        num = new string(' ', Math.Max(0, cells - num.Count(c => c is not ('.' or ':')))) + num;
        foreach (char ch in num)
        {
            if (ch is '.' or ':')
            {
                Box(new(x - gap * 0.75, y + h - t, t, t), on, 0);
                if (ch == ':') { Box(new(x - gap * 0.75, y + h * 0.3, t, t), on, 0); }
                x += t * 0.6;
                continue;
            }
            int bits = ch is >= '0' and <= '9' ? new[] { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F }[ch - '0'] : ch is '–' or '-' ? 0x40 : 0;
            for (int s = 0; s < 7; s++)
            {
                double m = y + h / 2, hx = x + t / 2, e = t / 2, k = t * 0.15;
                void H(double yy) => Shape((bits >> s & 1) == 1 ? on : off, null, true, new(hx + k, yy), new(hx + e, yy - e), new(x + w - t, yy - e), new(x + w - e - k, yy), new(x + w - t, yy + e), new(hx + e, yy + e));
                void V(double xx, double a, double b) => Shape((bits >> s & 1) == 1 ? on : off, null, true, new(xx, a + k), new(xx + e, a + e), new(xx + e, b - e), new(xx, b - k), new(xx - e, b - e), new(xx - e, a + e));
                switch (s)
                {
                    case 0: H(y + e); break;
                    case 1: V(x + w - e, y + e, m); break;
                    case 2: V(x + w - e, m, y + h - e); break;
                    case 3: H(y + h - e); break;
                    case 4: V(x + e, m, y + h - e); break;
                    case 5: V(x + e, y + e, m); break;
                    case 6: H(m); break;
                }
            }
            x += w + gap;
        }
        return x - gap - x0;
    }

    static double SegmentsWidth(int cells, double h) => cells * h * 0.71 - h * 0.17;
    int Cells(Metric m) => Metrics.Format(m, m.Wide, _s.Fahrenheit).Num.Count(char.IsDigit);

    Size Lcd(Groups groups)
    {
        const double rim = 9, cellH = 52, pad = 8;
        var items = groups.SelectMany(g => g.Items).ToList();
        int cols = items.Count <= 4 ? 2 : items.Count <= 9 ? 3 : 4, rows = (items.Count + cols - 1) / cols;
        var size = new Size();
        double cellW = items.Max(m => SegmentsWidth(Cells(m), 24) + Text(Parts(m).Unit.Trim(), 9, _dim, true).Width) + 16;
        cellW = Math.Max(cellW, items.Max(m => Text(Caption(m).ToUpperInvariant(), 9, _fg, true).Width) + 16);
        size = new(rim * 2 + pad * 2 + cols * cellW, rim * 2 + rows * cellH + 6);
        Box(new(size), Frozen(Color.FromRgb(0x2E, 0x31, 0x35)), 10);
        Box(new(rim, rim, size.Width - rim * 2, size.Height - rim * 2), _bg, 4);
        for (int i = 0; i < items.Count; i++)
        {
            var m = items[i];
            double x = rim + pad + i % cols * cellW, y = rim + 3 + i / cols * cellH;
            var (n, u) = Parts(m);
            Run(x, y + 10, 0, (Caption(m).ToUpperInvariant(), 9, _fg, true));
            double w = Segments(n, Cells(m), x, y + 19, 24, _fg, Fade(_fg, 16));
            Run(x + w + 4, y + 39, 0, (u.Trim() + (_s.Heat(m, _r[m.Id]) == 2 ? " !" : ""), 9, _fg, true));
            if (i % cols > 0) Line(x - 7, y + 5, x - 7, y + cellH - 7, Fade(_fg, 60));
            if (i >= cols) Line(x, y - 1, x + cellW - 14, y - 1, Fade(_fg, 60));
        }
        return size;
    }

    Size Terminal(Groups groups)
    {
        const double pad = 12, row = 18, size = 13;
        double ch = Text("0", size, _fg, false).Width, y = pad - 3, right = 0;
        Run(pad, y + 8, 0, ("$ ", size, _dim, false), ("temps --watch", size, _fg, false));
        y += row + 2;
        foreach (var (key, items) in groups)
        {
            double x = pad;
            Run(x, y + 8, 0, (Title(key).ToLowerInvariant(), size, _dim, false));
            x += ch * Math.Max(6, groups.Max(g => Title(g.Key).Length) + 2);
            foreach (var m in items)
            {
                var (n, u) = Parts(m);
                if (m.Kind == Kind.Percent)
                {
                    int on = (int)Math.Round(10 * (Metrics.Fraction(m, _r) ?? 0));
                    x += Run(x, y + 8, 0, ("[", size, _dim, false), (new string('#', on), size, FillColor(m), false), (new string('.', 10 - on), size, _dim, false), ("] ", size, _dim, false));
                }
                string text = Mark(m) + n + u.Replace(" ", "");
                int wide = (Mark(m) + Metrics.Format(m, m.Wide, _s.Fahrenheit).Num + Metrics.Format(m, m.Wide, _s.Fahrenheit).Unit.Trim()).Length;
                Run(x, y + 8, 0, (text, size, ValueColor(m), false));
                x += ch * (wide + 1);
            }
            right = Math.Max(right, x - ch);
            y += row;
        }
        Box(new(pad, y + 2, ch, 13), Fade(_fg, 190), 0);
        return new(Math.Max(right, ch * 15 + pad) + pad, y + row + 6);
    }

    Size Flip(Groups groups)
    {
        const double pad = 12, h = 44, w = 30;
        double x = pad, top = pad + 2;
        foreach (var (key, items) in groups)
        {
            double start = x;
            var (n, u) = Parts(items[0]);
            int cells = Cells(items[0]);
            string digits = n.PadLeft(items[0].Kind == Kind.Percent || items[0].Kind == Kind.Temp && !_s.Fahrenheit ? 2 : Math.Min(cells, 3));
            foreach (char c in digits)
            {
                bool dot = c is '.' or ':';
                double cw = dot ? 12 : w;
                Box(new(x, top, cw, h), Of("#2D2F33"), 4);
                Box(new(x, top, cw, h / 2), Of("#36393E"), 4);
                Box(new(x, top + h / 2 - 5, cw, 5), Of("#36393E"), 0);
                Run(x + cw / 2, top + h / 2, 0.5, (c.ToString(), 32, ValueColor(items[0]), true));
                Line(x, top + h / 2, x + cw, top + h / 2, Of("#131416"), 1.5);
                Box(new(x - 1, top + h / 2 - 4, 2, 8), Of("#0B0B0C"), 0);
                x += cw + 2;
            }
            double foot = Run((start + x - 2) / 2, top + h + 13, 0.5, (Title(key) + " ", 11, _dim, true), (u.Trim(), 11, _dim, false));
            string rest = string.Join("  ", items.Skip(1).Take(2).Select(m => { var (a, b) = Parts(m); return Mark(m) + a + b; }));
            foot = Math.Max(foot, Run((start + x - 2) / 2, top + h + 28, 0.5, (rest, 11, _fg, false)));
            x = Math.Max(x, start + foot) + 12;
        }
        bool two = groups.Any(g => g.Items.Count > 1);
        return new(x - 14 + pad, top + h + (two ? 42 : 28));
    }

    Size Tubes(Groups groups)
    {
        const double pad = 14, w = 27, h = 54;
        double x = pad;
        foreach (var (key, items) in groups)
        {
            double start = x;
            var (n, u) = Parts(items[0]);
            foreach (char c in n.PadLeft(items[0].Kind == Kind.Percent || items[0].Kind == Kind.Temp && !_s.Fahrenheit ? 2 : Math.Min(Cells(items[0]), 3)))
            {
                if (c is '.' or ':') { _dc?.DrawEllipse(_accent, null, new(x + 2, pad + h - 14), 2.2, 2.2); x += 8; continue; }
                var tube = new Rect(x, pad, w, h);
                _dc?.DrawRoundedRectangle(Of("#241A13"), Stroke(Of("#5B4A3C"), 1.2), tube, 12, 12);
                for (int k = 1; k < 5; k++) Line(x + k * w / 5, pad + 7, x + k * w / 5, pad + h - 9, Of("#33261B"));
                if (_dc != null && c != ' ')
                {
                    var t = Text(c.ToString(), 36, _fg, false);
                    var shape = t.BuildGeometry(new(x + w / 2 - t.Width / 2, pad + h / 2 + 36 * 0.34 - t.Baseline));
                    Brush lit = _s.Heat(items[0], _r[items[0].Id]) == 2 ? Hot : _accent;
                    foreach (var (width, a) in new[] { (9.0, (byte)26), (5.0, (byte)50), (2.4, (byte)150) }) _dc.DrawGeometry(null, Stroke(Fade(lit, a), width), shape);
                    _dc.DrawGeometry(Of("#FFE3C4"), null, shape);
                }
                Box(new(x + 3, pad + h - 5, w - 6, 6), Of("#0C0908"), 2);
                x += w + 4;
            }
            string rest = string.Join("  ", items.Skip(1).Take(2).Select(m => { var (a, b) = Parts(m); return Mark(m) + a + b; }));
            double foot = Run((start + x - 4) / 2, pad + h + 15, 0.5, (Title(key) + " ", 11, _dim, true), (u.Trim(), 11, _dim, false));
            foot = Math.Max(foot, Run((start + x - 4) / 2, pad + h + 31, 0.5, (rest, 11, _fg, false)));
            x = Math.Max(x, start + foot) + 12;
        }
        return new(x - 16 + pad, pad + h + (groups.Any(g => g.Items.Count > 1) ? 44 : 29));
    }

    // ---------- paper ----------

    Size Receipt(Groups groups)
    {
        const double pad = 16, row = 17, size = 12;
        double y = 22;
        var lines = groups.SelectMany(g => g.Items).ToList();
        double w = Math.Max(216, lines.Max(m => Text(Caption(m).ToUpperInvariant(), size, _fg, false).Width + Slot(m, size, true)) + pad * 2 + 30);
        w = Math.Ceiling(w / 9) * 9; // a whole number of teeth along the torn edge
        double h = 62 + (lines.Count + groups.Count - 1) * row - (groups.Count - 1) * 9 + 76;
        // torn bottom edge
        var edge = new List<Point> { new(0, 0), new(w, 0), new(w, h - 6) };
        for (double x = w; x > 0; x -= 9) edge.AddRange([new(x - 4.5, h), new(x - 9, h - 6)]);
        Shape(_bg, null, true, [.. edge]);

        Run(w / 2, y, 0.5, ("SHOWMYTEMPS", 15, _fg, true));
        Run(w / 2, y + 17, 0.5, (DateTime.Now.ToString("dd.MM.yyyy  HH:mm", CultureInfo.InvariantCulture), 10, _dim, false));
        y += 34;
        void Dashes() { if (_dc != null) _dc.DrawLine(new Pen(_dim, 1) { DashStyle = new([3, 3], 0) }, new(pad, y), new(w - pad, y)); }
        Dashes();
        y += 14;
        foreach (var (_, items) in groups)
        {
            foreach (var m in items)
            {
                var (n, u) = Parts(m);
                double a = Run(pad, y, 0, (Caption(m).ToUpperInvariant(), size, _fg, false));
                double b = Run(w - pad, y, 1, (n + u + (_s.Heat(m, _r[m.Id]) == 2 ? " !" : ""), size, _fg, true));
                double dot = Text(".", size, _dim, false).Width;
                int dots = (int)((w - pad * 2 - a - b) / dot) - 2;
                if (dots > 0) Run(w - pad - b - dot, y, 1, (new string('.', dots), size, Fade(_fg, 90), false));
                y += row;
            }
            y += row - 9;
        }
        y -= row - 9 - 2;
        Dashes();
        y += 10;
        // the bars are the values themselves, so the code really changes
        double bx = pad + 8;
        for (int i = 0; bx < w - pad - 8; i++)
        {
            double v = _r[lines[i % lines.Count].Id] ?? 0, bar = 1 + (int)(v * (i + 3)) % 3;
            Box(new(bx, y, bar, 24), _fg, 0);
            bx += bar + 1 + i * 7 % 3;
        }
        Run(w / 2, y + 33, 0.5, (Lang.L("THANK YOU, STAY COOL", "TEŞEKKÜRLER, SERİN KALIN"), 9, _dim, false));
        return new(w, h);
    }

    Size Metro(Groups groups)
    {
        const double pad = 20, top = 50, drop = 30;
        double step = Math.Max(84, groups.Max(g => Text(Title(g.Key), 11, _fg, true).Width) + 16);
        // the line runs along the top, dives once at 45 degrees and carries on below, like a real map
        int turn = (groups.Count + 1) / 2;
        Point Stop(int i) => new(pad + 14 + i * step, i < turn ? top : top + drop);
        bool low = groups.Count > turn;
        for (int i = 0; i + 1 < groups.Count; i++)
        {
            Point a = Stop(i), b = Stop(i + 1);
            var pen = Stroke(Group(groups[i].Key), 8);
            if (a.Y == b.Y) _dc?.DrawLine(pen, a, b);
            else Shape(null, pen, false, a, new(a.X + (step - drop) / 2, a.Y), new(b.X - (step - drop) / 2, b.Y), b);
        }
        for (int i = 0; i < groups.Count; i++)
        {
            var (key, items) = groups[i];
            var p = Stop(i);
            _dc?.DrawEllipse(Of("#FFFFFF"), Stroke(_fg, 3), p, 8, 8);
            Run(p.X, p.Y - 33, 0.5, (Title(key), 11, _fg, true));
            Val(items[0], 15, p.X, p.Y - 18, 0.5, true);
            for (int k = 1; k < Math.Min(3, items.Count); k++) Val(items[k], 11, p.X, p.Y + 4 + k * 15, 0.5);
        }
        int most = Math.Min(2, groups.Max(g => g.Items.Count - 1));
        return new(pad * 2 + 28 + (groups.Count - 1) * step, top + (low ? drop : 0) + 20 + most * 15);
    }

    Size Blueprint(Groups groups)
    {
        const double pad = 18, row = 44;
        double name = groups.Max(g => Text(Title(g.Key), 13, _fg, true).Width), w = 246 + Math.Max(44, name + 12);
        double h = pad + groups.Count * row + 30;
        Box(new(0, 0, w, h), _bg, 0);
        for (double x = 0; x <= w; x += 10) Line(x, 0, x, h, Fade(_fg, x % 50 == 0 ? (byte)44 : (byte)18));
        for (double yy = 0; yy <= h; yy += 10) Line(0, yy, w, yy, Fade(_fg, yy % 50 == 0 ? (byte)44 : (byte)18));
        _dc?.DrawRectangle(null, Stroke(_fg, 1.4, false), new(6, 6, w - 12, h - 12));
        double y = pad + 6, left = pad + Math.Max(44, name + 12), right = w - pad;
        foreach (var (key, items) in groups)
        {
            Run(pad, y + 14, 0, (Title(key), 13, _fg, true));
            var m = items.FirstOrDefault(m => Metrics.Fraction(m, _r) != null);
            double end = left + (right - left) * (m == null ? 1 : Math.Max(0.12, Metrics.Fraction(m, _r)!.Value));
            // a dimension line, as long as the value is high
            Line(left, y + 4, left, y + 22, _fg);
            Line(end, y + 4, end, y + 22, _fg);
            Line(left, y + 14, end, y + 14, _fg);
            Shape(_fg, null, true, new(left, y + 14), new(left + 8, y + 11), new(left + 8, y + 17));
            Shape(_fg, null, true, new(end, y + 14), new(end - 8, y + 11), new(end - 8, y + 17));
            if (end < right) _dc?.DrawLine(new Pen(_dim, 1) { DashStyle = new([4, 4], 0) }, new(end + 4, y + 14), new(right, y + 14));
            double tx = left + 2;
            foreach (var v in items.Take(4)) { Val(v, 13, tx, y + 31, 0, v == items[0]); tx += Slot(v, 13, v == items[0]) + 12; }
            y += row;
        }
        _dc?.DrawRectangle(_bg, Stroke(_fg, 1.2, false), new(w - 134, h - 28, 128, 22));
        Run(w - 128, h - 17, 0, (Lang.L("FIG. 1", "ŞEKİL 1"), 10, _fg, true), (Lang.L("   temperatures", "   sıcaklıklar"), 10, _fg, false));
        return new(w, h);
    }

    Size Note(Groups groups)
    {
        const double pad = 18, row = 27, fold = 22;
        double lab = groups.Max(g => Text(Title(g.Key), 14, _fg, true).Width) + 14;
        double w = Math.Max(170, pad * 2 + lab + groups.Max(g => g.Items.Take(3).Sum(m => Slot(m, 15) + 14))), h = pad + groups.Count * row + 18;
        Shape(_bg, null, true, new(0, 0), new(w, 0), new(w, h - fold), new(w - fold, h), new(0, h));
        Shape(Fade(Of("#B99B2E"), (byte)Math.Min(200, (_mine.Opacity ?? _design.Opacity) * 2)), null, true, new(w, h - fold), new(w - fold + 3, h - fold + 2), new(w - fold, h));
        Box(new(w / 2 - 30, 0, 60, 9), Fade(Of("#FFFFFF"), 90), 0); // tape
        double y = pad + 10;
        foreach (var (key, items) in groups)
        {
            Run(pad, y, 0, (Title(key), 14, _fg, true));
            double x = pad + lab;
            foreach (var m in items.Take(3))
            {
                double vw = Val(m, 15, x, y, 0);
                // circled by hand when it deserves attention
                if (_dc != null && (_s.Heat(m, _r[m.Id]) > 0 || m.Kind == Kind.Percent && _r[m.Id] >= 90))
                {
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        c.BeginFigure(new(x + vw * 0.7, y - 13), false, false);
                        c.BezierTo(new(x - 16, y - 16), new(x - 12, y + 15), new(x + vw * 0.45, y + 13), true, true);
                        c.BezierTo(new(x + vw + 16, y + 11), new(x + vw + 10, y - 15), new(x + vw * 0.5, y - 11), true, true);
                    }
                    _dc.DrawGeometry(null, Stroke(Of("#C2372B"), 1.6), g);
                }
                x += Slot(m, 15) + 14;
            }
            y += row;
        }
        return new(w, h);
    }

    Size Labels(Groups groups)
    {
        double y = 0, w = 0;
        int i = 0;
        foreach (var (key, items) in groups)
        {
            string text = Title(key) + "  " + string.Join("  ", items.Take(4).Select(m => { var (n, u) = Parts(m); return Mark(m) + n + u.Trim(); }));
            string wide = Title(key) + "  " + string.Join("  ", items.Take(4).Select(m => { var (n, u) = Metrics.Format(m, m.Wide, _s.Fahrenheit); return Mark(m) + n + u.Trim(); }));
            double tape = 16 + wide.Length * 11, x = i++ % 3 * 5; // stuck on by hand, never perfectly in line
            var plastic = ((SolidColorBrush)Group(key)).Color;
            bool hot = items.Any(m => _s.Heat(m, _r[m.Id]) == 2);
            if (hot) plastic = Parse("#D42A1E");
            byte a = (byte)((_mine.Opacity ?? _design.Opacity) * 255 / 100);
            Color dark = Color.FromArgb(a, (byte)(plastic.R * 0.52), (byte)(plastic.G * 0.52), (byte)(plastic.B * 0.52));
            Box(new(x, y, tape, 24), Frozen(dark), 1.5);
            Box(new(x, y + 2, tape, 5), Fade(Of("#FFFFFF"), (byte)(a / 9)), 0);
            // letters are punched one by one at a fixed pitch
            for (int c = 0; c < text.Length; c++) Run(x + 13 + c * 11, y + 12.5, 0.5, (text[c].ToString(), 15, Of("#F8F8F4"), true));
            w = Math.Max(w, x + tape);
            y += 27;
        }
        return new(w, y - 3);
    }

    // ---------- playful ----------

    Size Scoreboard(Groups groups)
    {
        const double h = 42, skew = 10;
        double x = 0;
        foreach (var (key, items) in groups)
        {
            double name = Text(Title(key), 14, _fg, true).Width + 22, big = Slot(items[0], 23, true), side = items.Count > 1 ? items.Skip(1).Take(2).Max(m => Slot(m, 11)) + 10 : 0, body = big + side + 26;
            void Slant(double l, double w, Brush b) => Shape(b, null, true, new(l + skew, 0), new(l + w + skew, 0), new(l + w, h), new(l, h));
            Slant(x, name, Group(key));
            Slant(x + name, body, _bg);
            Run(x + name / 2 + skew / 2, h / 2, 0.5, (Title(key), 14, Of("#10151C"), true));
            Val(items[0], 23, x + name + 15 + big, h / 2, 1, true);
            int k = 0;
            foreach (var m in items.Skip(1).Take(2)) Val(m, 11, x + name + body - 4, h / 2 + (items.Count == 2 ? 0 : k++ * 15 - 7), 1);
            x += name + body + 3;
        }
        return new(x - 3 + skew, h);
    }

    // 3x5 letters, one octal digit per row
    static readonly Dictionary<char, string> Font35 = new()
    {
        ['A'] = "25755", ['B'] = "65656", ['C'] = "74447", ['D'] = "65556", ['E'] = "74647", ['F'] = "74644", ['G'] = "74557", ['H'] = "55755", ['I'] = "72227",
        ['K'] = "55655", ['L'] = "44447", ['M'] = "57755", ['J'] = "11157", ['N'] = "65555", ['Q'] = "75571", ['V'] = "55552", ['X'] = "55255", ['Y'] = "55222", ['O'] = "75557", ['P'] = "75744", ['R'] = "65655", ['S'] = "74717", ['T'] = "72222",
        ['U'] = "55557", ['W'] = "55775", ['Z'] = "71247", ['0'] = "75557", ['1'] = "26227", ['2'] = "71747", ['3'] = "71317", ['4'] = "55711", ['5'] = "74717",
        ['6'] = "74757", ['7'] = "71122", ['8'] = "75757", ['9'] = "75717", ['.'] = "00002", [':'] = "02020", ['%'] = "51245", ['/'] = "11244", ['-'] = "00700",
        ['–'] = "00700", ['°'] = "66000", ['↓'] = "22272", ['↑'] = "27222",
    };

    double Pixel(string s, double x, double y, double p, Brush b)
    {
        foreach (char c in s.ToUpperInvariant())
        {
            if (Font35.TryGetValue(c, out var rows))
                for (int r = 0; r < 5; r++)
                    for (int i = 0; i < 3; i++)
                        if (((rows[r] - '0') >> (2 - i) & 1) == 1) Box(new(x + i * p, y + r * p, p, p), b, 0);
            x += p * (c == '.' ? 3 : 4);
        }
        return x;
    }

    Size Pixels(Groups groups)
    {
        const double p = 3, pad = 15, row = 27;
        double lab = groups.Max(g => Title(g.Key).Length) * p * 4 + 9, right = 0, y = pad;
        var ends = new List<double>();
        foreach (var (key, items) in groups)
        {
            double x = pad + lab;
            foreach (var m in items.Take(3)) { var (n, u) = Metrics.Format(m, m.Wide, _s.Fahrenheit); x += (Mark(m) + n + u.Trim()).Length * p * 4 + 9; }
            right = Math.Max(right, x + (items.Any(m => m.Kind == Kind.Percent) ? 10 * 9 : 0));
        }
        var size = new Size(right + pad - 6, pad * 2 + groups.Count * row - 12);
        Box(new(size), _bg, 0);
        Brush white = Of("#F4F4F8");
        foreach (var r in new Rect[] { new(6, 3, size.Width - 12, 3), new(6, size.Height - 6, size.Width - 12, 3), new(3, 6, 3, size.Height - 12), new(size.Width - 6, 6, 3, size.Height - 12) }) Box(r, white, 0);
        foreach (var (key, items) in groups)
        {
            Pixel(Title(key), pad, y, p, Group(key));
            double x = pad + lab;
            foreach (var m in items.Take(3))
            {
                if (m.Kind == Kind.Percent)
                {
                    // health bar
                    int on = (int)Math.Round(10 * (Metrics.Fraction(m, _r) ?? 0));
                    for (int i = 0; i < 10; i++) Box(new(x + i * 8, y + 1, 6, 13), i < on ? on >= 9 ? _accent : Of("#58D878") : Of("#34344A"), 0);
                    x += 10 * 8 + 10;
                }
                var (n, u) = Parts(m);
                var (wn, wu) = Metrics.Format(m, m.Wide, _s.Fahrenheit);
                Pixel(Mark(m) + n + u.Trim(), x, y, p, ValueColor(m) == _fg ? white : ValueColor(m));
                x += (Mark(m) + wn + wu.Trim()).Length * p * 4 + 9;
            }
            y += row;
        }
        return size;
    }

    Size Hud(Groups groups)
    {
        const double h = 150, edge = 96;
        // two tapes with a fixed pointer, like airspeed and altitude; everything else in the middle
        var tapes = groups.SelectMany(g => g.Items).Where(m => m.Kind == Kind.Temp).Take(2).ToList();
        var rest = groups.SelectMany(g => g.Items).Except(tapes).ToList();
        double mid = Math.Max(120, rest.Count == 0 ? 0 : rest.Max(m => Text(Caption(m).ToUpperInvariant(), 11, _dim, false).Width + Slot(m, 15, true) + 26));
        double tall = Math.Max(h, rest.Count * 21 + 24), left = tapes.Count > 0 ? edge : 8, w = left + mid + (tapes.Count > 1 ? edge : 8);
        void L(double a, double b, double c, double d, double t = 1.5) { Line(a, b, c, d, Of("#A0000000"), t + 2); Line(a, b, c, d, _fg, t); }
        for (int k = 0; k < tapes.Count; k++)
        {
            var m = tapes[k];
            double v = _r[m.Id] ?? 0, ax = k == 0 ? left - 22 : left + mid + 22, dir = k == 0 ? -1 : 1, cy = tall / 2;
            L(ax, 16, ax, tall - 16);
            for (double t = Math.Ceiling((v - 24) / 5) * 5; t <= v + 24; t += 5)
            {
                double ty = cy - (t - v) * (tall - 40) / 52;
                bool ten = t % 10 == 0;
                L(ax, ty, ax + dir * (ten ? 10 : 6), ty);
                if (ten && Math.Abs(ty - cy) > 15) Run(ax + dir * 15, ty, k == 0 ? 1 : 0, (_s.Fahrenheit ? (t * 9 / 5 + 32).ToString("0") : t.ToString("0"), 11, _fg, false));
            }
            double bx = k == 0 ? 4 : w - 52;
            Box(new(bx, cy - 12, 48, 24), Of("#C0061008"), 0);
            _dc?.DrawRectangle(null, Stroke(_fg, 1.5, false), new(bx, cy - 12, 48, 24));
            Val(m, 17, bx + 24, cy, 0.5, true);
            Run(ax, 8, 0.5, (Title(m.Group) is { Length: <= 5 } s ? s : Metrics.Short(m.Group), 11, _fg, true)); // no room for more beside the bracket
        }
        double y = tall / 2 - (rest.Count - 1) * 10.5;
        foreach (var m in rest)
        {
            Run(left + 8, y, 0, (Caption(m).ToUpperInvariant(), 11, _fg, false));
            Val(m, 15, left + mid - 8, y, 1, true, mark: false);
            y += 21;
        }
        double t0 = 3, l = left - 4, rr = left + mid + 4;
        foreach (var (bx, by, d) in new[] { (l, t0, 1), (rr, t0, 1), (l, tall - t0, -1), (rr, tall - t0, -1) }) L(bx, by, bx, by + 9 * d);
        L(l, t0, l + 14, t0); L(rr - 14, t0, rr, t0); L(l, tall - t0, l + 14, tall - t0); L(rr - 14, tall - t0, rr, tall - t0);
        return new(w, tall);
    }

    Size Words(Groups groups)
    {
        string V(Metric m) { var (n, u) = Parts(m); return n + u; }
        var bold = new List<(int At, int Length)>();
        var text = new System.Text.StringBuilder();
        void Say(string s, params string[] strong)
        {
            foreach (var b in strong) { int at = s.IndexOf(b, StringComparison.Ordinal); if (at >= 0) bold.Add((text.Length + at, b.Length)); }
            text.Append(s).Append('\n');
        }
        foreach (var (key, items) in groups)
        {
            string name = key switch { "cpu" => Lang.L("The processor", "İşlemci"), "gpu" => Lang.L("The graphics card", "Ekran kartı"), "disk" => Lang.L("The disk", "Disk"), _ => Metrics.GroupName(key) };
            if (_s.DeviceNames || _s.Names.ContainsKey(key)) name = Title(key);
            var temp = items.FirstOrDefault(m => m.Kind == Kind.Temp);
            var rest = items.Where(m => m != temp).ToList();
            if (temp != null && _r[temp.Id] is float t)
            {
                string mood = _s.Heat(temp, t) switch { 2 => Lang.L("is too hot", "çok sıcak"), 1 => Lang.L("is getting warm", "ısınıyor"), _ => t < 50 ? Lang.L("is cool", "serin") : Lang.L("is fine", "iyi durumda") };
                var load = Load(items);
                string work = load == null || _r[load.Id] is not float p ? "" : p >= 85 ? Lang.L($", working hard ({V(load)})", $", çok çalışıyor ({V(load)})") : p >= 25 ? Lang.L($", busy at {V(load)}", $", yükü {V(load)}") : Lang.L(", resting", ", dinleniyor");
                Say($"{name} {mood}: {V(temp)}{work}.", V(temp));
            }
            else if (key == "fps" && items[0].Id == "fps") Say(Lang.L($"The game runs at {V(items[0])} FPS.", $"Oyun {V(items[0])} FPS ile akıyor."), V(items[0]));
            else if (key == "sys") Say(Lang.L($"It is {V(items[0])}.", $"Saat {V(items[0])}."), V(items[0]));
            else if (Load(items) is { } load) Say(Lang.L($"{name} is {V(load)} full.", $"{name} {V(load)} dolu."), V(load));
            else Say($"{name}: {string.Join(", ", rest.Select(m => Mark(m) + V(m)))}.");
        }
        var ft = Text(text.ToString().TrimEnd(), 15, _fg, false);
        ft.MaxTextWidth = 268;
        ft.LineHeight = 22;
        foreach (var (at, n) in bold) ft.SetFontWeight(FontWeights.Bold, at, n);
        _dc?.DrawText(ft, new(18, 14));
        return new(304, ft.Height + 28);
    }

    // ---------- clean ----------

    /// The look every PC gamer knows from benchmark videos: colored names, big digits, small raised units.
    Size Classic(Groups groups)
    {
        const double size = 21, row = 27, pad = 8;
        var rows = new List<(string Key, string Label, Metric Main, Metric? Side)>();
        foreach (var (key, items) in groups)
        {
            var side = Load(items) is { } l && l != items[0] ? l : null;
            rows.Add((key, Mark(items[0]).Length > 0 ? Caption(items[0]) : Title(key), items[0], side)); // "NET ↓" when the name alone is not enough
            foreach (var m in items.Skip(1).Where(m => m != side)) rows.Add((key, Caption(m), m, null));
        }
        double Digits(Metric m) => Text(Metrics.Format(m, m.Wide, _s.Fahrenheit).Num, size, _fg, true).Width;
        double Unit(Metric m) => Text(Parts(m).Unit.Trim(), 11, _fg, true).Width;
        double name = rows.Max(r => Text(r.Label, size, _fg, true).Width), x1 = pad + name + 26 + rows.Max(r => Digits(r.Main)), w = x1 + 5 + rows.Max(r => Unit(r.Main));
        var sides = rows.Where(r => r.Side != null).Select(r => r.Side!).ToList();
        double x2 = sides.Count == 0 ? 0 : w + 22 + sides.Max(Digits);
        if (sides.Count > 0) w = x2 + 5 + sides.Max(Unit);
        double y = pad - 2;
        void Number(Metric m, double x, double cy)
        {
            var ink = m.Group == "fps" && _mine.Text.Length == 0 && ValueColor(m) == _fg ? Brushes.White : ValueColor(m);
            var (n, u) = Parts(m);
            Run(x, cy, 1, (n, size, ink, true));
            Run(x + 5, cy - 5, 0, (m.Id == "fps" ? "FPS" : u.Trim(), 11, ink, true));
        }
        foreach (var (key, label, main, side) in rows)
        {
            Run(pad, y + row / 2, 0, (label, size, Group(key), true));
            Number(main, x1, y + row / 2);
            if (side != null) Number(side, x2, y + row / 2);
            y += row;
        }
        return new(Math.Max(w, x1 + 5 + Text("FPS", 11, _fg, true).Width) + pad, y + pad - 2);
    }

    Size Dock(Groups groups)
    {
        double w = Math.Max(76, groups.Max(g => Math.Max(Math.Max(Text(Title(g.Key), 11, _dim, true).Width, Slot(g.Items[0], 19, true)), g.Items.Skip(1).Take(2).Select(m => Slot(m, 11)).DefaultIfEmpty(0).Max())) + 24), y = 14;
        for (int i = 0; i < groups.Count; i++)
        {
            var (key, items) = groups[i];
            if (i > 0) { Line(w / 2 - 12, y - 1, w / 2 + 12, y - 1, _track); y += 12; }
            Label(key, w / 2, y + 2, 0.5);
            Val(items[0], 19, w / 2, y + 20, 0.5, true);
            y += 36;
            foreach (var m in items.Skip(1).Take(2)) { Val(m, 11, w / 2, y + 1, 0.5); y += 15; }
            y += 4;
        }
        return new(w, y + 4);
    }

    Size Capsule(Groups groups)
    {
        const double h = 44;
        double x = 12;
        foreach (var (key, items) in groups)
        {
            var m = items[0];
            if (Metrics.Fraction(m, _r) is double f)
            {
                var c = new Point(x + 13, h / 2);
                ArcLine(c, 11, -90, 360, Stroke(Fade(Group(key), 60), 3));
                ArcLine(c, 11, -90, 360 * f, Stroke(_s.Heat(m, _r[m.Id]) == 2 ? Hot : Group(key), 3));
                x += 33;
            }
            else { _dc?.DrawEllipse(Group(key), null, new(x + 5, h / 2), 3.5, 3.5); x += 16; }
            double a = Val(m, 15, x, h / 2 - 6, 0, true);
            string second = items.Count > 1 ? $"{Mark(items[1])}{Parts(items[1]).Num}{Parts(items[1]).Unit}" : "";
            Run(x, h / 2 + 10, 0, (Title(key) + (second.Length > 0 ? " " : ""), 10, _dim, true), (second, 10, _dim, false));
            x += Math.Max(Slot(m, 15, true), Text(Title(key) + " " + second, 10, _dim, true).Width) + 14;
        }
        return new(x + 2, h);
    }
}
