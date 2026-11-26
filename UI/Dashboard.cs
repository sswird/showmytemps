using System.Drawing.Drawing2D;

namespace ShowMyTemps.UI;

/// "Performans" sayfası. Görev Yöneticisi'ndeki gibi: her bileşen için bir grafik, altında değerler.
internal sealed class Dashboard : UiControl
{
    private readonly App _app;
    private Snapshot _from = new(), _to = new();
    private readonly Tween _slide;

    public Dashboard(App app)
    {
        _app = app;
        _slide = new Tween(1, SlideFrame);
        Cursor = Cursors.Default;
        Height = PreferredHeight(S(700));
    }

    private double _lastFrame;

    // dört grafik ve onlarca yazı: kayarken saniyede ~60 kare yeter
    private void SlideFrame()
    {
        double now = Motion.NowMs;
        if (_slide.Running && now - _lastFrame < 15) return;
        _lastFrame = now;
        Invalidate();
    }

    /// Yeni ölçüm: sayılar eskisinden yenisine akar, grafikler bir adım sola kayar.
    public void Push(Snapshot s)
    {
        if (!Motion.Enabled || !_to.Ready || !s.Ready || !IsHandleCreated || !Visible)
        {
            _from = _to = s;
            _slide.Snap(1);
            return;
        }
        _from = Snapshot.Lerp(_from, _to, _slide.Value);
        _to = s;
        _slide.Snap(0);
        _slide.To(1, Math.Clamp(_app.St.IntervalMs / 3, 150, 340));
    }

    public void Reset(Snapshot s)
    {
        _from = _to = s;
        _slide.Snap(1);
    }

    private Snapshot Shown => _to.Ready ? Snapshot.Lerp(_from, _to, _slide.Value) : _app.Last;

    // ================= yerleşim =================

    private int Gap => S(10);
    private int BigH => S(256);
    private int SmallH => S(178);
    private int DiskH => S(70) + Math.Max(1, _app.Last.Disks.Length) * S(28);
    private bool TwoCols(int width) => width >= S(600);

    public int PreferredHeight(int width) => TwoCols(width)
        ? BigH + Gap + SmallH + Gap + DiskH
        : BigH * 2 + SmallH * 2 + DiskH + Gap * 4;

    private (Rectangle cpu, Rectangle gpu, Rectangle ram, Rectangle net, Rectangle disk) Rects(int width)
    {
        int gap = Gap;
        if (TwoCols(width))
        {
            int cw = (width - gap) / 2, w2 = width - cw - gap;
            int y2 = BigH + gap, y3 = y2 + SmallH + gap;
            return (new(0, 0, cw, BigH), new(cw + gap, 0, w2, BigH),
                    new(0, y2, cw, SmallH), new(cw + gap, y2, w2, SmallH),
                    new(0, y3, width, DiskH));
        }
        int y = 0;
        var cpu = new Rectangle(0, y, width, BigH); y += BigH + gap;
        var gpu = new Rectangle(0, y, width, BigH); y += BigH + gap;
        var ram = new Rectangle(0, y, width, SmallH); y += SmallH + gap;
        var net = new Rectangle(0, y, width, SmallH); y += SmallH + gap;
        return (cpu, gpu, ram, net, new Rectangle(0, y, width, DiskH));
    }

    public void Refresh(bool layoutMayChange)
    {
        if (layoutMayChange)
        {
            int h = PreferredHeight(Width);
            if (h != Height) Height = h;
        }
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        int h = PreferredHeight(Width);
        if (Height != h) Height = h;
        base.OnResize(e);
    }

    // ================= çizim =================

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        if (Width < S(240)) return;

        var s = _app.Last.Ready ? Shown : _app.Last;
        if (!s.Ready)
        {
            string msg = s.Error != null ? Lang.L("Sensörler açılamadı: ") + s.Error : "Sensörler okunuyor...";
            TextRenderer.DrawText(g, Lang.L(msg), Ui.Font(9f), new Point(0, S(4)), s.Error != null ? Ui.Danger : Ui.Sub, TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping);
            return;
        }

        var h = _app.History;
        var st = _app.St;
        var stats = _app.Stats;
        var (cpuR, gpuR, ramR, netR, diskR) = Rects(Width);

        // işlemci
        Panel(g, cpuR, "İşlemci", s.CpuName);
        var cpuG = GraphArea(cpuR, S(84));
        var (clo, chi) = TempRange(h, h.CpuTemp);
        Graph(g, cpuG, h, h.CpuTemp, null, clo, chi, "Sıcaklık", Deg(chi), Deg(clo));
        Values(g, cpuR, cpuG.Bottom + S(22),
        [
            ("Sıcaklık", Temp(s.CpuTemp), TempColor(s.CpuTemp, st.CpuWarn, st.CpuHot)),
            ("Kullanım", Pct(s.CpuLoad), Ui.Text),
            ("Güç", Watt(s.CpuPower), Ui.Text),
            ("Saat", s.CpuClock is float c ? Num(c / 1000f, "0.00") + " GHz" : "–", Ui.Text),
            ("En düşük", Temp(stats.CpuMin), Ui.Sub),
            ("En yüksek", Temp(stats.CpuMax), TempColor(stats.CpuMax, st.CpuWarn, st.CpuHot, Ui.Sub)),
        ]);

        // ekran kartı
        Panel(g, gpuR, "Ekran kartı", s.GpuName);
        var gpuG = GraphArea(gpuR, S(84));
        var (glo, ghi) = TempRange(h, h.GpuTemp);
        Graph(g, gpuG, h, h.GpuTemp, null, glo, ghi, "Sıcaklık", Deg(ghi), Deg(glo));
        Values(g, gpuR, gpuG.Bottom + S(22),
        [
            ("Sıcaklık", Temp(s.GpuTemp), TempColor(s.GpuTemp, st.GpuWarn, st.GpuHot)),
            ("Kullanım", Pct(s.GpuLoad), Ui.Text),
            ("Güç", Watt(s.GpuPower), Ui.Text),
            ("Saat", s.GpuClock is float gc ? Num(gc, "0") + " MHz" : "–", Ui.Text),
            ("VRAM", s.VramUsed is float vu && s.VramTotal is float vt && vt > 0
                ? $"{Num(vu / 1024f, "0.0")} / {Num(vt / 1024f, "0")} GB" : "–", Ui.Text),
            ("Fan", s.GpuFan is float f ? Num(f, "0") + " RPM" : "–", Ui.Text),
        ]);

        // bellek
        Panel(g, ramR, "Bellek", s.RamTotal is float rt ? Num(rt, "0") + " GB" : "");
        var ramG = GraphArea(ramR, S(48));
        Graph(g, ramG, h, h.RamLoad, null, 0, 100, "Kullanım", "%100", "%0");
        Values(g, ramR, ramG.Bottom + S(22),
        [
            ("Kullanılan", s.RamUsed is float u ? Num(u, "0.0") + " GB" : "–", Ui.Text),
            ("Boş", s.RamUsed is float u2 && s.RamTotal is float t2 ? Num(t2 - u2, "0.0") + " GB" : "–", Ui.Text),
            ("Kullanım", Pct(s.RamLoad), Ui.Text),
        ]);

        // ağ
        Panel(g, netR, "Ağ", "");
        var netG = GraphArea(netR, S(48));
        float netMax = NiceMax(h, h.NetDown, h.NetUp);
        Graph(g, netG, h, h.NetDown, h.NetUp, 0, netMax, "İndirme / yükleme", Rate(netMax), "0");
        Values(g, netR, netG.Bottom + S(22),
        [
            ("İndirme", Rate(s.NetDown), Ui.Text),
            ("Yükleme", Rate(s.NetUp), Ui.Text),
        ]);

        // diskler
        Panel(g, diskR, "Diskler", "");
        DiskTable(g, diskR, s);
    }

    private RectangleF GraphArea(Rectangle r, int height) =>
        new(r.X + S(14), r.Y + S(60), r.Width - S(28), height);

    private void Panel(Graphics g, Rectangle r, string title, string sub)
    {
        var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
        Fill(g, Ui.Card, rf, S(6));
        Stroke(g, Ui.Line, rf, S(6));

        var tf = Ui.Font(9.5f, true);
        int tw = TextRenderer.MeasureText(title, tf).Width;
        TextRenderer.DrawText(g, Lang.L(title), tf, new Point(r.X + S(14), r.Y + S(11)), Ui.Text, TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping);
        if (sub.Length > 0)
            TextRenderer.DrawText(g, Lang.L(sub), Ui.Font(8.5f),
                new Rectangle(r.X + S(14) + tw + S(10), r.Y + S(12), r.Width - tw - S(38), S(18)), Ui.Sub,
                TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.Right);
    }

    /// Çizgi grafik: çerçeve, ızgara, üstte ve altta ölçek yazıları. İkinci seri gri çizgi olarak çizilir.
    private void Graph(Graphics g, RectangleF a, History h, float[] main, float[]? second, float lo, float hi,
        string title, string hiLabel, string loLabel)
    {
        var small = Ui.Font(7.75f);
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, Lang.L(title), small, new Point((int)a.X, (int)a.Y - S(19)), Ui.Sub, flags);
        TextRenderer.DrawText(g, Lang.L(hiLabel), small, new Rectangle((int)a.X, (int)a.Y - S(19), (int)a.Width, S(14)), Ui.Sub, flags | TextFormatFlags.Right);
        TextRenderer.DrawText(g, Lang.L(Duration()), small, new Point((int)a.X, (int)a.Bottom + S(3)), Ui.Faint, flags);
        TextRenderer.DrawText(g, Lang.L(loLabel), small, new Rectangle((int)a.X, (int)a.Bottom + S(3), (int)a.Width, S(14)), Ui.Faint, flags | TextFormatFlags.Right);

        var old = g.SmoothingMode;
        var clipState = g.Save();
        g.SmoothingMode = SmoothingMode.None;
        using (var grid = new Pen(Ui.Mix(Ui.Card, Ui.Line, 0.55f)))
        {
            for (int i = 1; i < 4; i++) g.DrawLine(grid, a.X, a.Y + a.Height * i / 4, a.Right, a.Y + a.Height * i / 4);
            for (int i = 1; i < 10; i++) g.DrawLine(grid, a.X + a.Width * i / 10, a.Y, a.X + a.Width * i / 10, a.Bottom);
        }
        using (var frame = new Pen(Ui.Line)) g.DrawRectangle(frame, a.X, a.Y, a.Width, a.Height);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.SetClip(a); // kayarken çerçevenin dışına taşmasın

        if (second != null) Series(g, a, h, second, lo, hi, Ui.Sub, fill: false);
        Series(g, a, h, main, lo, hi, Ui.Accent, fill: true);
        g.Restore(clipState);
        g.SmoothingMode = old;
    }

    private void Series(Graphics g, RectangleF a, History h, float[] data, float lo, float hi, Color color, bool fill)
    {
        if (h.Count < 2) return;
        var pts = new List<PointF>(h.Count + 1);
        float step = a.Width / (History.Len - 1);
        // yeni nokta sağdan içeri kayarak girer
        float x0 = a.Right - (h.Count - 1) * step + (1 - _slide.Value) * step;
        float span = Math.Max(0.001f, hi - lo);
        if (h.Count == History.Len && _slide.Value < 1 && !float.IsNaN(h.At(data, 0)))
            pts.Add(new PointF(x0 - step, a.Bottom - Math.Clamp((h.At(data, 0) - lo) / span, 0, 1) * a.Height));
        for (int i = 0; i < h.Count; i++)
        {
            float v = h.At(data, i);
            if (float.IsNaN(v)) continue;
            pts.Add(new PointF(x0 + i * step, a.Bottom - Math.Clamp((v - lo) / span, 0, 1) * a.Height));
        }
        if (pts.Count < 2) return;
        var arr = pts.ToArray();
        if (fill)
        {
            using var path = new GraphicsPath();
            path.AddLines(arr);
            path.AddLine(arr[^1], new PointF(arr[^1].X, a.Bottom));
            path.AddLine(new PointF(arr[^1].X, a.Bottom), new PointF(arr[0].X, a.Bottom));
            path.CloseFigure();
            using var b = new SolidBrush(Color.FromArgb(36, color));
            g.FillPath(b, path);
        }
        using var pen = new Pen(color, fill ? Math.Max(1.3f, S(1.4f)) : 1f);
        g.DrawLines(pen, arr);
    }

    private void Values(Graphics g, Rectangle r, float top, (string label, string value, Color color)[] items)
    {
        const int cols = 3;
        float x0 = r.X + S(14), cw = (r.Width - S(28)) / (float)cols;
        var lf = Ui.Font(8f);
        var vf = Ui.Font(11f, true);
        for (int i = 0; i < items.Length; i++)
        {
            var (label, value, color) = items[i];
            int x = (int)(x0 + i % cols * cw);
            int y = (int)(top + i / cols * S(40));
            TextRenderer.DrawText(g, Lang.L(label), lf, new Point(x, y), Ui.Sub, TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping);
            TextRenderer.DrawText(g, Lang.L(value), vf, new Rectangle(x, y + S(14), (int)cw - S(6), S(22)), color,
                TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }

    private void DiskTable(Graphics g, Rectangle r, Snapshot s)
    {
        var st = _app.St;
        int x = r.X + S(14), w = r.Width - S(28);
        int[] col = [x, x + (int)(w * 0.40), x + (int)(w * 0.56), x + (int)(w * 0.74)];
        int right = x + w;
        var head = Ui.Font(8f);
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        int y = r.Y + S(42);
        TextRenderer.DrawText(g, Lang.L("Disk"), head, new Point(col[0], y), Ui.Sub, flags);
        TextRenderer.DrawText(g, Lang.L("Sıcaklık"), head, new Point(col[1], y), Ui.Sub, flags);
        TextRenderer.DrawText(g, Lang.L("Okuma"), head, new Point(col[2], y), Ui.Sub, flags);
        TextRenderer.DrawText(g, Lang.L("Yazma"), head, new Point(col[3], y), Ui.Sub, flags);
        TextRenderer.DrawText(g, Lang.L("Dolu"), head, new Rectangle(x, y, w, S(16)), Ui.Sub, flags | TextFormatFlags.Right);

        y += S(20);
        if (s.Disks.Length == 0)
        {
            TextRenderer.DrawText(g, Lang.L("Disk bulunamadı"), Ui.Font(9f), new Point(col[0], y + S(6)), Ui.Faint, flags);
            return;
        }
        using var line = new Pen(Ui.Line);
        var vf = Ui.Font(9f);
        foreach (var d in s.Disks)
        {
            g.DrawLine(line, x, y, right, y);
            int ty = y + S(6);
            TextRenderer.DrawText(g, Lang.L(d.Name), vf, new Rectangle(col[0], ty, col[1] - col[0] - S(8), S(18)), Ui.Text, flags);
            TextRenderer.DrawText(g, Lang.L(Temp(d.Temp)), vf, new Point(col[1], ty), TempColor(d.Temp, st.DiskWarn, st.DiskHot), flags);
            TextRenderer.DrawText(g, Lang.L(Rate(d.Read)), vf, new Point(col[2], ty), Ui.Text, flags);
            TextRenderer.DrawText(g, Lang.L(Rate(d.Write)), vf, new Point(col[3], ty), Ui.Text, flags);
            TextRenderer.DrawText(g, Lang.L(Pct(d.Used)), vf, new Rectangle(x, ty, w, S(18)), Ui.Text, flags | TextFormatFlags.Right);
            y += S(28);
        }
    }

    // ================= ölçek ve biçim =================

    private static (float lo, float hi) TempRange(History h, float[] data)
    {
        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < h.Count; i++)
        {
            float v = h.At(data, i);
            if (float.IsNaN(v)) continue;
            lo = Math.Min(lo, v);
            hi = Math.Max(hi, v);
        }
        if (lo > hi) return (30, 90);
        lo = MathF.Floor((lo - 5) / 10) * 10;
        hi = MathF.Ceiling((hi + 5) / 10) * 10;
        if (hi - lo < 20) hi = lo + 20;
        return (lo, hi);
    }

    /// Ağ grafiği için yuvarlak bir üst sınır (1, 2, 5, 10 ... KB/s, MB/s).
    private static float NiceMax(History h, float[] a, float[] b)
    {
        float max = 0;
        for (int i = 0; i < h.Count; i++)
        {
            float x = h.At(a, i), y = h.At(b, i);
            if (!float.IsNaN(x)) max = Math.Max(max, x);
            if (!float.IsNaN(y)) max = Math.Max(max, y);
        }
        max = Math.Max(max * 1.1f, 100 * 1024);
        float p = MathF.Pow(10, MathF.Floor(MathF.Log10(max)));
        foreach (var m in new[] { 1f, 2f, 5f, 10f })
            if (m * p >= max) return m * p;
        return 10 * p;
    }

    private string Duration()
    {
        float sec = History.Len * _app.St.IntervalMs / 1000f;
        return sec >= 90 ? Num(sec / 60f, "0.#") + Lang.L(" dk") : Num(sec, "0") + Lang.L(" sn");
    }

    private static string Num(float v, string fmt) => v.ToString(fmt, Ui.Tr);

    private string Deg(float c) => Num(_app.St.Fahrenheit ? c * 9f / 5f + 32f : c, "0") + "°";

    private string Temp(float? c)
    {
        if (c is not float v) return "–";
        return _app.St.Fahrenheit ? Num(v * 9f / 5f + 32f, "0") + " °F" : Num(v, "0") + " °C";
    }

    private static Color TempColor(float? c, int warn, int hot, Color? normal = null) =>
        c is not float v ? Ui.Faint : v >= hot ? Ui.Hot : v >= warn ? Ui.Warm : normal ?? Ui.Text;

    private static string Pct(float? v) => v is float x ? (Lang.En ? Num(x, "0") + "%" : "%" + Num(x, "0")) : "–";

    private static string Watt(float? v) => v is float x ? Num(x, x < 10 ? "0.0" : "0") + " W" : "–";

    private static string Rate(float? bytesPerSec)
    {
        if (bytesPerSec is not float b) return "–";
        float kb = b / 1024f;
        if (kb < 1000) return Num(kb, kb < 10 ? "0.0" : "0") + " KB/s";
        float mb = kb / 1024f;
        if (mb < 1000) return Num(mb, mb < 10 ? "0.0" : "0") + " MB/s";
        return Num(mb / 1024f, "0.00") + " GB/s";
    }
}
