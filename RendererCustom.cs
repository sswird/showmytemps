using System.Drawing.Drawing2D;

namespace ShowMyTemps;

/// "Özel" düzen: kullanıcının seçtiği değerler, seçtiği sırayla ve her biri seçtiği biçimde.
/// Dört dizilim: satırlar, gruplu (RTSS gibi tek satırda bileşen), yatay şerit, kutular.
internal sealed partial class Renderer
{
    private readonly record struct Cell(Metric M, int Style, string Pre, string Val, string Unit, Brush Color, float? Frac);

    private const int StyleNumber = 0, StyleBar = 1, StyleGraph = 2, StyleRing = 3;

    private Snapshot _snap = new();

    private Size Custom(Snapshot s)
    {
        _snap = s;
        var cells = new List<Cell>();
        foreach (var it in _st.Items)
        {
            if (!it.On || Metrics.Get(it.Id) is not Metric m) continue;
            if (m.Group == "gpu" && s.GpuName.Length == 0) continue;
            if (m.Group == "disk" && s.Disks.Length == 0) continue;
            float? v = Metrics.Value(m.Id, s);
            var (pre, val, unit, color) = Format(m, v);
            cells.Add(new Cell(m, it.Style, pre, val, unit, color, Metrics.Fraction(m, s, v, History)));
        }
        if (cells.Count == 0) return Message(s, "Veriler sekmesinden en az bir değer aç");
        return _st.Arrange switch
        {
            1 => CustomGrouped(cells),
            2 => CustomStrip(cells),
            3 => CustomTiles(cells),
            _ => CustomRows(cells),
        };
    }

    private (string pre, string val, string unit, Brush color) Format(Metric m, float? v)
    {
        string pre = m.Prefix;
        if (m.Kind == MetricKind.Time) return (pre, DateTime.Now.ToString("HH:mm"), "", _fg);
        if (v is not float x) return (pre, "–", "", _faint);
        switch (m.Kind)
        {
            case MetricKind.Temp:
                var (warn, hot) = m.Id == "gpu.hotspot" ? (_st.GpuWarn + 12, _st.GpuHot + 12) : m.Group switch
                {
                    "gpu" => (_st.GpuWarn, _st.GpuHot),
                    "disk" => (_st.DiskWarn, _st.DiskHot),
                    _ => (_st.CpuWarn, _st.CpuHot),
                };
                var (tv, tb) = Temp(x, warn, hot);
                return (pre, tv, TempUnit, tb);
            case MetricKind.Pct: return s_pctAfter ? (pre, x.ToString("0", Inv), "%", _fg) : (pre + "%", x.ToString("0", Inv), "", _fg);
            case MetricKind.Ghz: return (pre, (x / 1000f).ToString("0.00", Inv), " GHz", _fg);
            case MetricKind.Mhz: return (pre, x.ToString("0", Inv), " MHz", _fg);
            case MetricKind.Watt: return (pre, Watts(x), " W", _fg);
            case MetricKind.Gb: return (pre, x.ToString("0.0", Inv), " GB", _fg);
            case MetricKind.Vram: return (pre, (x / 1024f).ToString("0.0", Inv), " GB", _fg);
            case MetricKind.Rpm: return (pre, x.ToString("0", Inv), " RPM", _fg);
            case MetricKind.Rate:
                var (rv, ru) = Rate(x);
                return (pre, rv, ru, _fg);
            case MetricKind.Fps: return (pre, x.ToString("0", Inv), "", FpsBrush(x));
            case MetricKind.Ms: return (pre, x.ToString("0.0", Inv), " ms", _fg);
            default: return (pre, x.ToString("0", Inv), "", _fg);
        }
    }

    /// Değer hücresinin sabit genişliği (değer değiştikçe panel titremesin).
    private float SlotW(Metric m, Font valueFont)
    {
        string pre = m.Prefix + (m.Kind == MetricKind.Pct ? "%" : "");
        var (val, unit) = m.Kind switch
        {
            MetricKind.Temp => ("100", TempUnit),
            MetricKind.Pct => ("100", ""),
            MetricKind.Ghz => ("8,88", " GHz"),
            MetricKind.Mhz => ("8888", " MHz"),
            MetricKind.Watt => ("888", " W"),
            MetricKind.Gb or MetricKind.Vram => ("88,8", " GB"),
            MetricKind.Rpm => ("8888", " RPM"),
            MetricKind.Rate => ("99,9", " MB/s"),
            MetricKind.Time => ("88:88", ""),
            MetricKind.Fps => ("999", ""),
            MetricKind.Ms => ("99,9", " ms"),
            _ => ("888", ""),
        };
        return W(pre, _unit!) + W(val, valueFont) + W(unit, _unit!);
    }

    private (string, Font, Brush)[] Parts(Cell c, Font valueFont) =>
        [(c.Pre, _unit!, _dim), (c.Val, valueFont, c.Color), (c.Unit, _unit!, _dim)];

    /// Çubuk/halka/grafik rengi: ısı modunda değere göre; değilse uyarı rengi ya da çubuk rengi.
    private Brush BarBrush(Cell c)
    {
        if (HeatMode)
        {
            float f = c.M.Kind == MetricKind.Temp && Metrics.Value(c.M.Id, _snap) is float t
                ? TempHeat(t, Warn(c.M), Hot(c.M))
                : c.Frac ?? 0;
            if (c.M.Kind == MetricKind.Fps) f = 1 - f; // FPS'te düşük olan kötü
            return HeatBrush(f);
        }
        return c.Color == _fg || c.Color == _faint || (c.Color is SolidBrush sb && Array.IndexOf(_heatCache, sb) >= 0) ? _bar : c.Color;
    }

    private int Warn(Metric m) => m.Group switch { "gpu" => _st.GpuWarn, "disk" => _st.DiskWarn, _ => _st.CpuWarn };
    private int Hot(Metric m) => m.Group switch { "gpu" => _st.GpuHot, "disk" => _st.DiskHot, _ => _st.CpuHot };

    private float BarH => BarThickness;

    // ---------- satırlar: her değer kendi satırında ----------

    private Size CustomRows(List<Cell> cells)
    {
        float k = _k, d = _dens;
        _P = 12 * k * (0.85f + 0.15f * d) * _pad;
        float labelW = 0, valW = 0;
        foreach (var c in cells)
        {
            labelW = Math.Max(labelW, LabelW(c.M.Label));
            valW = Math.Max(valW, SlotW(c.M, _small!));
        }
        bool anyRing = cells.Any(c => c.Style == StyleRing && c.Frac != null);
        bool anyWide = cells.Any(c => c.Style is StyleBar or StyleGraph);
        float ring = 15 * k;
        float width = _P * 2 + labelW + 16 * k + valW + (anyRing ? ring + 7 * k : 0);
        if (anyWide) width = Math.Max(width, 190 * k);
        float right = width - _P;
        float rowH = 21 * k * (0.75f + 0.25f * d);

        _y = 7 * k * d * _pad;
        string? prevLabel = null;
        foreach (var c in cells)
        {
            float b = _y + rowH * 0.72f;
            // aynı etiket alt alta tekrar etmesin (CPU bir kez yazılır, altındaki değerler hizalı durur)
            if (c.M.Label != prevLabel)
            {
                if (prevLabel != null)
                {
                    Sep(_y + 1.5f * k * d, _P, right);
                    _y += 3 * k * d; b += 3 * k * d;
                }
                Lbl(c.M.Label, _P, b);
                prevLabel = c.M.Label;
            }
            float valueRight = right;
            if (anyRing)
            {
                if (c.Style == StyleRing && c.Frac is float f)
                    MiniRing(right - ring, b - 4.5f * k - ring / 2, ring, f, BarBrush(c));
                valueRight = right - ring - 7 * k;
            }
            Run(valueRight, b, Align.Right, Parts(c, _small!));
            _y += rowH;

            if (c.Style == StyleBar && c.Frac is float bf)
            {
                MiniBar(_P, _y - 2 * k, right - _P, bf, BarBrush(c));
                _y += BarH + 3 * k * d;
            }
            else if (c.Style == StyleGraph && c.M.Kind != MetricKind.Time)
            {
                SparkArea(new RectangleF(_P, _y, right - _P, 18 * k), c);
                _y += 18 * k + 5 * k * d;
            }
        }
        _y += 7 * k * d * _pad;
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(_y));
    }

    // ---------- gruplu: aynı bileşenin değerleri tek satırda (RTSS gibi) ----------

    private Size CustomGrouped(List<Cell> cells)
    {
        var lines = new List<(string label, List<Cell> items)>();
        foreach (var c in cells)
        {
            if (lines.Count > 0 && lines[^1].items[0].M.Group == c.M.Group) lines[^1].items.Add(c);
            else lines.Add((Metrics.GroupLabel(c.M.Group), [c]));
        }

        float k = _k, d = _dens;
        _P = 12 * k * (0.85f + 0.15f * d) * _pad;
        float gap = 12 * k;
        float labelW = lines.Max(l => LabelW(l.label));
        float x0 = _P + labelW + 12 * k;
        float width = 0;
        foreach (var l in lines)
        {
            float w = x0;
            foreach (var c in l.items) w += SlotW(c.M, _small!) + gap;
            width = Math.Max(width, w - gap + _P);
        }
        float rowH = 21 * k * (0.75f + 0.25f * d);

        _y = 7 * k * d * _pad;
        bool firstLine = true;
        foreach (var (label, items) in lines)
        {
            if (!firstLine) Sep(_y, _P, width - _P);
            firstLine = false;
            float b = _y + rowH * 0.72f;
            Lbl(label, _P, b);
            float x = x0;
            foreach (var c in items)
            {
                float slot = SlotW(c.M, _small!);
                Run(x + slot, b, Align.Right, Parts(c, _small!));
                x += slot + gap;
            }
            _y += rowH;
        }
        _y += 7 * k * d * _pad;
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(_y));
    }

    // ---------- yatay: tek satır; etiket sadece bileşen değişince yazılır ----------

    private Size CustomStrip(List<Cell> cells)
    {
        float k = _k, d = _dens;
        float h = 30 * k * (0.8f + 0.2f * d) * (0.7f + 0.3f * _pad);
        float b = h / 2 + 4.5f * k;
        _x = 12 * k * (0.85f + 0.15f * d) * _pad;
        float pad = _x;
        string? group = null;
        foreach (var c in cells)
        {
            if (c.M.Group != group)
            {
                if (group != null) _x += 13 * k * d;
                group = c.M.Group;
                _x += Lbl(Metrics.GroupLabel(group), _x, b) + 7 * k;
            }
            else _x += 7 * k;

            float slot = SlotW(c.M, _small!);
            Run(_x + slot, b, Align.Right, Parts(c, _small!));
            if (c.Style == StyleBar && c.Frac is float f) MiniBar(_x, b + 4 * k, slot, f, BarBrush(c));
            _x += slot;
            if (c.Style == StyleGraph && c.M.Kind != MetricKind.Time)
            {
                SparkArea(new RectangleF(_x + 5 * k, b - 12 * k, 34 * k, 13 * k), c);
                _x += 39 * k;
            }
            else if (c.Style == StyleRing && c.Frac is float rf)
            {
                float rd = 14 * k;
                MiniRing(_x + 5 * k, b - 4.5f * k - rd / 2, rd, rf, BarBrush(c));
                _x += rd + 5 * k;
            }
        }
        _x += pad;
        return new Size((int)Math.Ceiling(_x), (int)Math.Ceiling(h));
    }

    // ---------- kutular: her değer kendi kutusunda ----------

    private Size CustomTiles(List<Cell> cells)
    {
        float k = _k, d = _dens;
        int cols = Math.Clamp(_st.GridCols, 1, 6);
        int used = Math.Min(cols, cells.Count);
        int rows = (cells.Count + cols - 1) / cols;
        float pad = 8 * k * _pad, gap = 6 * k;
        bool anyRing = cells.Any(c => c.Style == StyleRing && c.Frac != null);
        float ringD = 30 * k;
        float tileW = Math.Max(88 * k, cells.Max(c => SlotW(c.M, _big!)) + 18 * k + (anyRing ? ringD + 6 * k : 0));
        float tileH = 58 * k * (0.85f + 0.15f * d);
        float width = pad * 2 + used * tileW + (used - 1) * gap;
        float height = pad * 2 + rows * tileH + (rows - 1) * gap;

        using var tileBrush = _g == null ? null :
            new SolidBrush(_hasBg ? Color.FromArgb(16, _fg.Color) : Color.FromArgb(160, _themeBg));
        for (int i = 0; i < cells.Count; i++)
        {
            var c = cells[i];
            float x = pad + i % cols * (tileW + gap);
            float y = pad + i / cols * (tileH + gap);
            if (_g != null)
                using (var tp = Rounded(new RectangleF(x, y, tileW, tileH), Math.Min(_st.Radius * k, 6 * k)))
                    _g.FillPath(tileBrush!, tp);

            Text(TileText(c.M), _label!, LabelBrush(c.M.Label), x + 8 * k, y + 15 * k);
            float vb = y + 15 * k + 21 * k;
            Run(x + 8 * k, vb, Align.Left, Parts(c, _big!));

            if (c.Style == StyleBar && c.Frac is float f)
                MiniBar(x + 8 * k, y + tileH - 8 * k, tileW - 16 * k, f, BarBrush(c));
            else if (c.Style == StyleGraph && c.M.Kind != MetricKind.Time)
                SparkArea(new RectangleF(x + 8 * k, y + tileH - 17 * k, tileW - 16 * k, 11 * k), c);
            else if (c.Style == StyleRing && c.Frac is float rf)
                MiniRing(x + tileW - 8 * k - ringD, y + (tileH - ringD) / 2, ringD, rf, BarBrush(c));
        }
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(height));
    }

    // ---------- küçük parçalar ----------

    private void MiniBar(float x, float y, float w, float frac, Brush color) => DrawBar(x, y, w, BarH, frac, color);

    private void MiniRing(float x, float y, float d, float frac, Brush color)
    {
        if (_g == null) return;
        float sw = Math.Max(2f, d * 0.17f);
        var r = new RectangleF(x + sw / 2, y + sw / 2, d - sw, d - sw);
        using (var tp = new Pen(_track.Color, sw)) _g.DrawEllipse(tp, r);
        float sweep = 360 * Math.Clamp(frac, 0, 1);
        if (sweep > 0.5f)
            using (var vp = new Pen(((SolidBrush)color).Color, sw)) _g.DrawArc(vp, r, -90, sweep);
    }

    /// Bir değerin son okumalarından küçük bir çizgi grafik.
    private void SparkArea(RectangleF a, Cell c) => SparkSeries(a, c.M.Id, c.M.Kind, ((SolidBrush)BarBrush(c)).Color);

    /// fadeLeft > 0 ise sol kısımda saydamdan başlayıp asıl renge geçen fırça (yazıların altı sakin kalsın).
    private static Brush Fade(RectangleF a, Color c, float fadeLeft)
    {
        if (fadeLeft <= 0) return new SolidBrush(c);
        var lg = new LinearGradientBrush(new RectangleF(a.X - 1, a.Y - 1, a.Width + 2, a.Height + 2), Color.FromArgb(0, c), c, 0f);
        lg.Blend = new Blend { Factors = [0f, 0.15f, 1f, 1f], Positions = [0f, fadeLeft * 0.5f, fadeLeft, 1f] };
        return lg;
    }

    /// Bir serinin son okumaları: dolgulu çizgi grafik. Ölçek değerin türüne göre seçilir.
    private void SparkSeries(RectangleF a, string id, MetricKind kind, Color color, int fillAlpha = 56, float lineW = 0,
        bool baseline = true, float fadeLeft = 0)
    {
        if (_g == null || a.Width < 4) return;
        if (baseline)
            using (var tp = new Pen(_track.Color, Math.Max(1f, _k))) _g.DrawLine(tp, a.Left, a.Bottom, a.Right, a.Bottom);
        var h = History;
        if (h == null || h.Count < 2) return;
        var series = h.Series(id);

        float lo, hi;
        switch (kind)
        {
            case MetricKind.Pct:
                lo = 0; hi = 100;
                break;
            case MetricKind.Temp or MetricKind.Ghz or MetricKind.Mhz or MetricKind.Watt or MetricKind.Rpm
                or MetricKind.Fps or MetricKind.Ms:
                // sıfırdan değil, son okumaların aralığından ölçekle (yoksa grafik dolu bir bloğa döner)
                (lo, hi) = (float.MaxValue, float.MinValue);
                for (int i = Math.Max(0, h.Count - _st.GraphLen); i < h.Count; i++)
                {
                    float v = h.At(series, i);
                    if (float.IsNaN(v)) continue;
                    lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                }
                if (lo > hi) return;
                float minSpan = kind switch
                {
                    MetricKind.Temp => 16, MetricKind.Ghz or MetricKind.Mhz => 400, MetricKind.Watt => 30,
                    MetricKind.Fps => 30, MetricKind.Ms => 6, _ => 400,
                };
                float pad = (hi - lo) * 0.15f;
                lo -= pad; hi += pad;
                if (hi - lo < minSpan) { float mid = (hi + lo) / 2; lo = mid - minSpan / 2; hi = mid + minSpan / 2; }
                if (lo < 0) { hi -= lo; lo = 0; }
                break;
            case MetricKind.Vram when _snap.VramTotal is float vt && vt > 0:
                lo = 0; hi = vt;
                break;
            case MetricKind.Gb when _snap.RamTotal is float rt && rt > 0:
                lo = 0; hi = rt;
                break;
            default:
                lo = 0; hi = Math.Max(h.Max(id) * 1.15f, Metrics.Floor(kind));
                break;
        }

        int len = Math.Clamp(_st.GraphLen, 2, History.Len);
        int n = Math.Min(h.Count, len), first = h.Count - n;
        var pts = new List<PointF>(n);
        float step = a.Width / (len - 1);
        float x0 = a.Right - (n - 1) * step;
        float span = Math.Max(0.001f, hi - lo);
        for (int i = first; i < h.Count; i++)
        {
            float v = h.At(series, i);
            if (float.IsNaN(v)) continue;
            pts.Add(new PointF(x0 + (i - first) * step, a.Bottom - Math.Clamp((v - lo) / span, 0, 1) * (a.Height - _k) - _k * 0.5f));
        }
        if (pts.Count < 2) return;
        var arr = pts.ToArray();
        using (var path = new GraphicsPath())
        {
            path.AddLines(arr);
            path.AddLine(arr[^1], new PointF(arr[^1].X, a.Bottom));
            path.AddLine(new PointF(arr[^1].X, a.Bottom), new PointF(arr[0].X, a.Bottom));
            path.CloseFigure();
            using var fb = Fade(a, Color.FromArgb(fillAlpha * color.A / 255, color), fadeLeft);
            _g.FillPath(fb, path);
        }
        using var lb = Fade(a, color, fadeLeft);
        using var lp = new Pen(lb, lineW > 0 ? lineW : Math.Max(1.2f, 1.3f * _k)) { LineJoin = LineJoin.Round };
        _g.DrawLines(lp, arr);
    }
}
