using System.Drawing.Drawing2D;

namespace ShowMyTemps;

/// Ek düzenler; her biri kendine özgü bir biçim: kartlar, dikey çubuklar, ilerleme çubukları, rozetler,
/// dikey şerit, dijital (yedi bölmeli rakamlar), büyük rakamlar, terminal, noktalar, ikili kutular, dalgalar.
/// Hepsi aynı ölç/çiz kodunu kullanır: g=null iken sadece ölçülür.
internal sealed partial class Renderer
{
    /// Bir bileşenin (FPS, işlemci, ekran kartı...) düzenlerin ihtiyaç duyduğu özeti.
    private sealed class Comp
    {
        public string Key = "";            // FPS, CPU, GPU, RAM, DISK, NET
        public string Name = "";           // donanım adı (adlar kapalıysa boş)
        public string Pre = "";            // değerin önündeki küçük işaret (↓)
        public string Value = "–";         // ana değer
        public string Unit = "";           // birimi
        public bool UnitFirst;             // Türkçe yüzde: %58
        public Brush Color = null!;        // ana değerin rengi
        public float? Frac;                // 0..1 doluluk: yük, bellek, FPS...
        public float Heat;                 // 0..1 ısı (ısı renginde çizim için)
        public float? TempC;               // sıcaklık (°C), varsa
        public string Sub = "";            // ikinci değer: yük, kare süresi, kullanılan bellek...
        public string Short = "";          // dar yerler için kısa ikinci değer
        public readonly List<(string V, string U)> Extras = new(4); // saat hızı, güç, VRAM, fan, okuma/yazma
        public string Series = "";         // grafik için geçmiş serisi
        public MetricKind Kind = MetricKind.Temp;
    }

    private Font? _giant;
    private float _aGiant;
    private readonly List<(RectangleF R, float Rad)> _cards = [];

    /// Tek bir panel yerine her parçanın kendi zemini olan düzenler.
    private bool OwnPanels => _st.Layout is Layouts.Cards or Layouts.Badges;

    private const string NoData = "Bu düzende gösterilecek veri yok";

    // ================= ortak veri =================

    private List<Comp> Comps(Snapshot s)
    {
        _snap = s;
        var st = _st;
        var list = new List<Comp>(7);
        if (st.ShowFps && s.Fps is float fps)
        {
            float top = Math.Max(Math.Max(60f, History?.Max("fps") ?? 0), fps);
            var c = new Comp { Key = "FPS", Value = fps.ToString("0", Inv), Color = FpsBrush(fps), Series = "fps", Kind = MetricKind.Fps };
            c.Frac = Math.Clamp(fps / top, 0, 1);
            c.Heat = fps < 30 ? 1 : fps < 50 ? 0.7f : 0.15f;
            if (s.FrameMs is float ms) c.Sub = c.Short = ms.ToString("0.0", Inv) + " ms";
            list.Add(c);
        }
        if (st.ShowCpu)
        {
            var c = TempComp("CPU", s.CpuName, s.CpuTemp, st.CpuWarn, st.CpuHot, s.CpuLoad, "cpu.temp");
            if (st.CpuClock) c.Extras.Add((s.CpuClock is float cc ? (cc / 1000f).ToString("0.00", Inv) : "–", " GHz"));
            if (st.CpuPower) c.Extras.Add((Watts(s.CpuPower), " W"));
            list.Add(c);
        }
        if (st.ShowGpu && s.GpuName.Length > 0)
        {
            var c = TempComp("GPU", s.GpuName, s.GpuTemp, st.GpuWarn, st.GpuHot, s.GpuLoad, "gpu.temp");
            if (st.GpuClock) c.Extras.Add((Num(s.GpuClock), " MHz"));
            if (st.GpuPower) c.Extras.Add((Watts(s.GpuPower), " W"));
            if (st.GpuVram && s.VramUsed is float vu) c.Extras.Add(((vu / 1024f).ToString("0.0", Inv), " GB"));
            if (st.GpuFan && s.GpuFan is float fan) c.Extras.Add((fan.ToString("0", Inv), " RPM"));
            list.Add(c);
        }
        if (st.ShowRam)
        {
            var c = new Comp
            {
                Key = "RAM", Value = Num(s.RamLoad), Unit = s.RamLoad is null ? "" : "%", UnitFirst = !s_pctAfter,
                Color = _fg, Series = "ram.load", Kind = MetricKind.Pct,
            };
            if (s.RamLoad is float rl) { c.Frac = Math.Clamp(rl / 100f, 0, 1); c.Heat = c.Frac.Value; }
            if (s.RamUsed is float u)
            {
                c.Sub = u.ToString("0.0", Inv) + (s.RamTotal is float t ? " / " + t.ToString("0", Inv) : "") + " GB";
                c.Short = u.ToString("0.0", Inv) + " GB";
            }
            list.Add(c);
        }
        if (st.ShowDisk)
            foreach (var dk in s.Disks)
            {
                var c = TempComp("DISK", dk.Name, dk.Temp, st.DiskWarn, st.DiskHot, dk.Activity, "disk.temp");
                c.Sub = c.Short = "";
                if (st.DiskRates)
                {
                    var (rv, ru) = Rate(dk.Read);
                    var (wv, wu) = Rate(dk.Write);
                    c.Extras.Add(("R " + rv, ru));
                    c.Extras.Add(("W " + wv, wu));
                }
                list.Add(c);
            }
        if (st.ShowNet && (s.NetDown != null || s.NetUp != null))
        {
            var (dv, du) = Rate(s.NetDown);
            var (uv, uu) = Rate(s.NetUp);
            var (us, uus) = RateShort(s.NetUp);
            float top = Math.Max(1024f * 1024f, History?.Max("net.down") ?? 0);
            var c = new Comp
            {
                Key = "NET", Pre = "↓ ", Value = dv, Unit = du, Color = _fg, Series = "net.down", Kind = MetricKind.Rate,
                Sub = "↑ " + uv + uu, Short = "↑ " + us + uus,
            };
            if (s.NetDown is float nd) c.Frac = Math.Clamp(nd / Math.Max(top, nd), 0, 1);
            list.Add(c);
        }
        return list;
    }

    private Comp TempComp(string key, string name, float? temp, int warn, int hot, float? load, string series)
    {
        var (tv, tb) = Temp(temp, warn, hot);
        return new Comp
        {
            Key = key, Name = _st.ShowNames ? name : "", Value = tv, Unit = TempUnit, Color = tb, TempC = temp,
            Heat = temp is float t ? TempHeat(t, warn, hot) : 0,
            Frac = load is float l ? Math.Clamp(l / 100f, 0, 1) : null,
            Sub = load is null ? "" : Pct(load), Short = load is null ? "" : Pct(load),
            Series = series, Kind = MetricKind.Temp,
        };
    }

    private (string, Font, Brush)[] ValueParts(Comp c, Font vf, Font uf) =>
        c.UnitFirst && c.Unit.Length > 0
            ? [(c.Pre, uf, _dim), (c.Unit, uf, _dim), (c.Value, vf, c.Color)]
            : [(c.Pre, uf, _dim), (c.Value, vf, c.Color), (c.Unit, uf, _dim)];

    private static string Template(Comp c) => c.Kind switch
    {
        MetricKind.Temp => "100",
        MetricKind.Fps => "999",
        MetricKind.Pct => "100",
        MetricKind.Rate => "99,9",
        _ => c.Value,
    };

    /// Değerin en geniş hâli: değer değiştikçe düzen titremesin.
    private float ValueSlot(Comp c, Font vf, Font uf) =>
        W(c.Pre, uf) + W(c.Unit, uf) + Math.Max(W(Template(c), vf), W(c.Value, vf));

    private (string, Font, Brush)[] ExtrasParts(Comp c, Font f, int max = 99)
    {
        var parts = new List<(string, Font, Brush)>(6);
        int n = Math.Min(max, c.Extras.Count);
        for (int i = 0; i < n; i++)
        {
            if (i > 0) parts.Add(("   ", f, _dim));
            parts.Add((c.Extras[i].V, f, _fg));
            parts.Add((c.Extras[i].U, f, _dim));
        }
        return [.. parts];
    }

    private float ExtrasW(Comp c, Font f, int max = 99)
    {
        float w = 0;
        foreach (var p in ExtrasParts(c, f, max)) w += W(p.Item1, p.Item2);
        return w;
    }

    /// Bileşen rengi (noktalar, rozetler): ısı modunda sıcaklığa göre, değilse bileşenin rengi.
    private Brush GroupBrush(Comp c)
    {
        if (HeatMode && c.TempC != null) return HeatBrush(c.Heat);
        return c.Key switch
        {
            "CPU" => _gCpu, "GPU" => _gGpu, "RAM" => _gRam, "DISK" => _gDisk, "NET" => _gNet, "FPS" => _gFps, _ => _dim,
        };
    }

    private Color CompColor(Comp c) =>
        ((SolidBrush)(HeatMode ? HeatBrush(c.TempC != null ? c.Heat : c.Frac ?? 0) : _bar)).Color;

    /// Bu düzenlerde parçaların kendi zemini var: yerleri ölçüm sırasında not edilir, zemin bir kez çizilip saklanır.
    private void AddCard(RectangleF r, float rad)
    {
        if (_g == null) _cards.Add((r, rad));
    }

    private void DrawCards(Graphics g, float ox, float oy, int m)
    {
        // önce tüm gölgeler, sonra kartlar: bir kartın gölgesi komşusunun üstüne binmesin
        if (m > 0)
            foreach (var (r0, rad) in _cards)
                DrawShadow(g, Offset(r0, ox, oy), rad, (int)MathF.Ceiling(m * 0.7f));
        foreach (var (r0, rad) in _cards)
        {
            var rr = Offset(r0, ox, oy);
            DrawPanel(g, rr, rad, 0);
            if (!_st.AccentStrip) continue;
            using var path = Rounded(rr, rad);
            var state = g.Save();
            g.SetClip(path);
            g.FillRectangle(_bar, rr.X, rr.Y, 3 * _k, rr.Height);
            g.Restore(state);
        }
    }

    private static RectangleF Offset(RectangleF r, float ox, float oy) =>
        new(r.X + ox + 0.5f, r.Y + oy + 0.5f, r.Width - 1, r.Height - 1);

    private string CardsKey()
    {
        var sb = new System.Text.StringBuilder(_cards.Count * 18);
        foreach (var (r, rad) in _cards)
            sb.Append((int)r.X).Append(',').Append((int)r.Y).Append(',').Append((int)r.Width).Append(',')
              .Append((int)r.Height).Append(',').Append((int)rad).Append(';');
        return sb.ToString();
    }

    /// Yazıyı dikeyde ortalamak için taban çizgisi (büyük harf yüksekliği yazı boyunun ~%72'si).
    private static float Mid(float cy, Font f) => cy + f.Size * 0.36f;

    private Pen Hairline(int alphaMul = 2) =>
        new(Color.FromArgb(Math.Min(255, _track.Color.A * alphaMul + 10), _track.Color), Math.Max(1f, MathF.Round(_k)));

    // ================= Kartlar: her bileşen ayrı, yüzen bir kart =================

    private Size Cards(Snapshot s)
    {
        var comps = Comps(s);
        if (comps.Count == 0) return Message(new Snapshot { Ready = true }, NoData);
        float k = _k, d = _dens;
        Font hero = _huge!, small = _small!, unit = _unit!;
        float pad = 11 * k * (0.85f + 0.15f * d) * _pad;
        float gap = 6 * k * (0.7f + 0.3f * d);
        float heroW = 0, rightW = 0;
        foreach (var c in comps)
        {
            heroW = Math.Max(heroW, ValueSlot(c, hero, unit));
            rightW = Math.Max(rightW, Math.Max(W(c.Sub, small), ExtrasW(c, unit, 2)));
        }
        float cardW = Math.Max(196 * k, pad * 2 + heroW + 18 * k + rightW);
        float rad = _st.Radius * k;
        float capH = hero.Size * 0.72f;
        float y = 0;
        foreach (var c in comps)
        {
            float top = y;
            float b1 = top + pad + _label!.Size * 0.74f;
            float b2 = b1 + 9 * k * d + capH;
            bool bar = c.Frac is float && _st.BarStyle != 0;
            float bottom = b2 + (bar ? 10 * k + BarThickness : 6 * k) + pad;
            AddCard(new RectangleF(0, top, cardW, bottom - top), rad);

            float lw = Lbl(c.Key, pad, b1);
            if (c.Name.Length > 0)
                Text(Ellipsize(c.Name, unit, cardW - pad * 2 - lw - 8 * k), unit, _faint, pad + lw + 8 * k, b1);
            Run(pad - hero.Size * 0.03f, b2, Align.Left, ValueParts(c, hero, unit));
            float rx = cardW - pad;
            bool ex = c.Extras.Count > 0;
            if (c.Sub.Length > 0) Run(rx, ex ? b2 - capH * 0.62f : b2, Align.Right, (c.Sub, small, _fg));
            if (ex) Run(rx, b2, Align.Right, ExtrasParts(c, unit, 2));
            if (bar) DrawBar(pad, b2 + 10 * k, cardW - pad * 2, BarThickness, c.Frac!.Value, BarFor(c.Frac!.Value));
            y = bottom + gap;
        }
        return new Size((int)Math.Ceiling(cardW), (int)Math.Ceiling(y - gap));
    }

    // ================= Dikey çubuklar: ekolayzer gibi, alttan dolan sütunlar =================

    private Size VBars(Snapshot s)
    {
        float k = _k, d = _dens;
        Font small = _small!, unit = _unit!;
        var groups = new List<(string Key, List<(string V, string U, bool UF, Brush C, float F, Brush B)> Cols)>();
        foreach (var c in Comps(s))
        {
            var cols = new List<(string, string, bool, Brush, float, Brush)>(3);
            if (c.TempC is float t)
                cols.Add((c.Value, "°", false, c.Color, Math.Clamp(t / 100f, 0, 1), HeatMode ? HeatBrush(c.Heat) : _bar));
            if (c.Key == "FPS" && c.Frac is float ff)
                cols.Add((c.Value, "", false, c.Color, ff, HeatMode ? HeatBrush(1 - ff) : _bar));
            else if (c.Key is "CPU" or "GPU" or "RAM" && c.Frac is float lf)
                cols.Add((Num(lf * 100), "%", !s_pctAfter, _fg, lf, BarFor(lf)));
            if (c.Key == "GPU" && _st.GpuVram && s.VramUsed is float vu && s.VramTotal is float vt && vt > 0)
                cols.Add(((vu / 1024f).ToString("0.0", Inv), "G", false, _fg, Math.Clamp(vu / vt, 0, 1), BarFor(vu / vt)));
            if (cols.Count > 0) groups.Add((c.Key, cols));
        }
        if (groups.Count == 0) return Message(new Snapshot { Ready = true }, NoData);

        float pad = 12 * k * (0.85f + 0.15f * d) * _pad;
        float barW = _st.BarStyle switch { 0 => 7 * k, 2 => 15 * k, _ => 11 * k };
        float slot = Math.Max(barW + 12 * k, W("100", small) + W("%", unit) + 7 * k);
        float groupGap = 9 * k;
        float barH = 74 * k * (0.8f + 0.2f * d);
        float vb = pad + small.Size * 0.74f;
        float top = vb + 8 * k;
        float bottom = top + barH;
        float lb = bottom + 9 * k + _label!.Size * 0.74f;
        float x = pad;
        for (int gi = 0; gi < groups.Count; gi++)
        {
            var (key, cols) = groups[gi];
            if (gi > 0) x += groupGap;
            float gx = x;
            foreach (var col in cols)
            {
                float cx = x + slot / 2;
                Run(cx, vb, Align.Center, col.UF && col.U.Length > 0
                    ? [(col.U, unit, _dim), (col.V, small, col.C)]
                    : [(col.V, small, col.C), (col.U, unit, _dim)]);
                VBar(cx - barW / 2, top, barW, barH, col.F, col.B);
                x += slot;
            }
            Lbl(key, (gx + x) / 2, lb, Align.Center);
        }
        return new Size((int)Math.Ceiling(x + pad), (int)Math.Ceiling(lb + 4 * k + pad * 0.85f));
    }

    private bool Glow => _st.PanelStyle == 2 || _st.Theme == "neon";

    /// Dikey kapsül: alttan dolar; neon görünümde dolu kısım hafifçe parlar.
    private void VBar(float x, float y, float w, float h, float frac, Brush brush)
    {
        if (_g == null) return;
        var track = new RectangleF(x, y, w, h);
        using (var tp = Rounded(track, w / 2))
        using (var tb = new SolidBrush(Color.FromArgb(Math.Max((int)_track.Color.A, 34), _track.Color)))
            _g.FillPath(tb, tp);
        float fh = h * Math.Clamp(frac, 0, 1);
        if (fh < 0.5f) return;
        fh = Math.Max(fh, w);
        var c = brush is SolidBrush sb ? sb.Color : _bar.Color;
        var fr = new RectangleF(x, y + h - fh, w, fh);
        if (Glow)
            for (int i = 3; i >= 1; i--)
            {
                float gr = i * 2.4f * _k;
                using var gp = Rounded(RectangleF.Inflate(fr, gr, gr), w / 2 + gr);
                using var gb = new SolidBrush(Color.FromArgb(15, c));
                _g.FillPath(gb, gp);
            }
        using var fp = Rounded(fr, w / 2);
        using var lg = new LinearGradientBrush(new RectangleF(fr.X, fr.Y - 0.5f, fr.Width, fr.Height + 1),
            c, Color.FromArgb(c.A, Mix(c, Color.Black, 0.38f)), 90f);
        _g.FillPath(lg, fp);
    }

    // ================= İlerleme çubukları: yazı çubuğun içinde =================

    private Size FillBars(Snapshot s)
    {
        var comps = Comps(s);
        if (comps.Count == 0) return Message(new Snapshot { Ready = true }, NoData);
        float k = _k, d = _dens;
        Font small = _small!, unit = _unit!;
        float pad = 10 * k * (0.85f + 0.15f * d) * _pad;
        float h = 24 * k * (0.8f + 0.2f * d) * Math.Max(1f, _st.ValueSize / 100f);
        float gap = 6 * k * d;
        float barW = 178 * k * Math.Max(1f, _st.ValueSize / 100f);
        float outW = 0;
        foreach (var c in comps)
            outW = Math.Max(outW, c.TempC != null ? W("100", small) + W("°", unit) : W(OutsideText(c), unit));
        float width = pad * 2 + barW + (outW > 0 ? 11 * k + outW : 0);
        float y = pad;
        foreach (var c in comps)
        {
            var r = new RectangleF(pad, y, barW, h);
            InsideBar(r, c.Frac ?? 0, BarFor(c.Frac ?? 0), c.Key, InsideText(c));
            float b = Mid(r.Y + h / 2, small);
            if (c.TempC != null) Run(width - pad, b, Align.Right, (c.Value, small, c.Color), ("°", unit, _dim));
            else if (OutsideText(c).Length > 0) Run(width - pad, Mid(r.Y + h / 2, unit), Align.Right, (OutsideText(c), unit, _dim));
            y += h + gap;
        }
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(y - gap + pad));
    }

    private string InsideText(Comp c) => c.Key switch
    {
        "FPS" => c.Value,
        "NET" => c.Pre + c.Value + c.Unit,
        _ => c.Frac is float f ? Pct(f * 100) : "–",
    };

    private static string OutsideText(Comp c) => c.Key switch
    {
        "CPU" or "GPU" or "DISK" => "",
        "RAM" => c.Short,
        _ => c.Sub,
    };

    /// İçinde yazı olan dolgu çubuğu. Dolu kısmın üstündeki yazı zıt renkte çizilir, çubuk yazıyı yutmaz.
    private void InsideBar(RectangleF r, float frac, Brush fill, string key, string value)
    {
        float k = _k;
        float tx = r.X + 10 * k, vx = r.Right - 10 * k;
        float lb = Mid(r.Y + r.Height / 2, _label!), vb = Mid(r.Y + r.Height / 2, _small!);
        if (_g == null)
        {
            Lbl(key, tx, lb);
            Run(vx, vb, Align.Right, (value, _small!, _fg));
            return;
        }
        float rad = Math.Min(r.Height / 2, Math.Max(_st.Radius * k, 3 * k));
        using var track = Rounded(r, rad);
        using (var tb = new SolidBrush(Color.FromArgb(Math.Max((int)_track.Color.A, 42), _track.Color))) _g.FillPath(tb, track);
        float fw = r.Width * Math.Clamp(frac, 0, 1);
        var fr = new RectangleF(r.X, r.Y, fw > 0.5f ? Math.Max(fw, rad * 2) : 0, r.Height);
        var fc = fill is SolidBrush sb ? sb.Color : _bar.Color;
        using var fp = Rounded(fr, rad);
        if (fr.Width > 0)
            using (var lg = new LinearGradientBrush(new RectangleF(fr.X - 0.5f, fr.Y, fr.Width + 1, fr.Height),
                       Color.FromArgb(fc.A, Mix(fc, Color.Black, 0.2f)), fc, 0f))
                _g.FillPath(lg, fp);

        // boş kısımda normal renkler
        var state = _g.Save();
        _g.SetClip(track);
        if (fr.Width > 0) _g.SetClip(fp, CombineMode.Exclude);
        Lbl(key, tx, lb);
        Run(vx, vb, Align.Right, (value, _small!, _fg));
        _g.Restore(state);
        if (fr.Width <= 0) return;

        // dolu kısımda zıt renk
        var on = fc.GetBrightness() > 0.55f ? Color.FromArgb(235, 14, 14, 18) : Color.FromArgb(250, 255, 255, 255);
        state = _g.Save();
        _g.SetClip(fp);
        int fx = _fx;
        _fx = 0;
        using (var ob = new SolidBrush(on))
        {
            Lbl(key, tx, lb, Align.Left, ob);
            Run(vx, vb, Align.Right, (value, _small!, ob));
        }
        _fx = fx;
        _g.Restore(state);
    }

    // ================= Rozetler: her bileşen ayrı bir hap =================

    private Size Badges(Snapshot s)
    {
        var comps = Comps(s);
        if (comps.Count == 0) return Message(new Snapshot { Ready = true }, NoData);
        float k = _k, d = _dens;
        Font small = _small!, unit = _unit!;
        float ch = 27 * k * (0.85f + 0.15f * d);
        float px = 11 * k * _pad, dot = 6 * k, gap = 6 * k;
        float maxRow = 310 * k * Math.Max(1f, _st.ValueSize / 100f);
        var widths = new float[comps.Count];
        for (int i = 0; i < comps.Count; i++)
        {
            var c = comps[i];
            float w = px + dot + 7 * k + LabelW(c.Key) + 7 * k + ValueSlot(c, small, unit);
            if (c.Short.Length > 0) w += 17 * k + W(c.Short, unit);
            widths[i] = w + px;
        }
        float x = 0, y = 0, width = 0;
        for (int i = 0; i < comps.Count; i++)
        {
            if (x > 0 && x + widths[i] > maxRow) { x = 0; y += ch + gap; }
            Badge(comps[i], x, y, widths[i], ch);
            x += widths[i] + gap;
            width = Math.Max(width, x - gap);
        }
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(y + ch));
    }

    private void Badge(Comp c, float x, float y, float w, float h)
    {
        float k = _k;
        AddCard(new RectangleF(x, y, w, h), h / 2);
        float cy = y + h / 2;
        float px = 11 * k * _pad, dot = 6 * k;
        float cx = x + px;
        _g?.FillEllipse(GroupBrush(c), cx, cy - dot / 2, dot, dot);
        cx += dot + 7 * k;
        cx += Lbl(c.Key, cx, Mid(cy, _label!)) + 7 * k;
        Run(cx, Mid(cy, _small!), Align.Left, ValueParts(c, _small!, _unit!));
        if (c.Short.Length == 0) return;
        float sx = x + w - px - W(c.Short, _unit!);
        if (_g != null)
            using (var lp = Hairline(3))
                _g.DrawLine(lp, sx - 9 * k, cy - h * 0.24f, sx - 9 * k, cy + h * 0.24f);
        Run(sx, Mid(cy, _unit!), Align.Left, (c.Short, _unit!, _dim));
    }

    // ================= Dikey şerit: ekran kenarına dayanan dar sütun, ikonlu =================

    private Size Dock(Snapshot s)
    {
        var comps = Comps(s);
        if (comps.Count == 0) return Message(new Snapshot { Ready = true }, NoData);
        float k = _k, d = _dens;
        Font small = _small!, unit = _unit!;
        float pad = 10 * k * _pad, icon = 17 * k;
        float colW = 0;
        foreach (var c in comps)
        {
            colW = Math.Max(colW, DockValueW(c));
            colW = Math.Max(colW, W(c.Short, unit));
        }
        float width = Math.Max(56 * k, colW + pad * 2);
        float cx = width / 2;
        float y = pad + 2 * k;
        for (int i = 0; i < comps.Count; i++)
        {
            var c = comps[i];
            if (i > 0)
            {
                float sy = MathF.Round(y + 6 * k * d) + 0.5f;
                if (_g != null)
                    using (var lp = Hairline())
                        _g.DrawLine(lp, cx - width * 0.24f, sy, cx + width * 0.24f, sy);
                y += 12 * k * d;
            }
            DockIcon(c.Key, cx, y + icon / 2, icon);
            y += icon + 6 * k;
            float vb = y + small.Size * 0.74f;
            Run(cx, vb, Align.Center, DockValue(c));
            y = vb + 4 * k;
            if (c.Short.Length > 0)
            {
                float sb = y + unit.Size * 0.74f;
                Run(cx, sb, Align.Center, (c.Short, unit, _dim));
                y = sb + 3 * k;
            }
        }
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(y + pad));
    }

    private (string, Font, Brush)[] DockValue(Comp c)
    {
        if (c.TempC != null) return [(c.Value, _small!, c.Color), ("°", _unit!, _dim)];
        if (c.Key == "NET")
        {
            var (v, u) = RateShort(_snap.NetDown);
            return [("↓", _unit!, _dim), (v, _small!, _fg), (u, _unit!, _dim)];
        }
        return ValueParts(c, _small!, _unit!);
    }

    private float DockValueW(Comp c)
    {
        float w = 0;
        foreach (var p in DockValue(c)) w += W(p.Item1, p.Item2);
        return Math.Max(w, W("100", _small!) + W("%", _unit!));
    }

    private void DockIcon(string key, float cx, float cy, float size)
    {
        if (!LabelIcons.TryGetValue(key, out var icon))
        {
            Lbl(key, cx, Mid(cy, _label!), Align.Center);
            return;
        }
        if (_g == null) return;
        var r = new RectangleF(cx - size / 2, cy - size / 2, size, size);
        var color = ((SolidBrush)LabelBrush(key)).Color;
        if (_fx == 1) UI.Icons.Draw(_g, icon, new RectangleF(r.X + _shadowOff, r.Y + _shadowOff, size, size), _shade.Color, 2f);
        else if (_fx == 2) UI.Icons.Draw(_g, icon, r, _outline.Color, 4.2f);
        UI.Icons.Draw(_g, icon, r, color, 2f);
    }

    // ================= Dijital: yedi bölmeli LCD rakamlar =================

    private Size Digital(Snapshot s)
    {
        var comps = Comps(s).Where(c => c.Key != "NET").ToList();
        if (comps.Count == 0) return Message(new Snapshot { Ready = true }, NoData);
        float k = _k, d = _dens, vs = _st.ValueSize / 100f;
        Font unit = _unit!;
        float pad = 12 * k * (0.85f + 0.15f * d) * _pad;
        float segH = 25 * k * vs, segS = 13 * k * vs;
        float labelW = 0, unitW = 0;
        foreach (var c in comps)
        {
            labelW = Math.Max(labelW, LabelW(c.Key));
            unitW = Math.Max(unitW, W(DigitalUnit(c), unit));
        }
        bool anySec = comps.Any(c => c.Key is "CPU" or "GPU" && c.Frac != null);
        float secW = anySec ? SegWidth(3, segS) + 3 * k + W("%", unit) : 0;
        float mainW = SegWidth(3, segH);
        float xSec = pad + labelW + 16 * k;
        float xMain = xSec + (anySec ? secW + 16 * k : 0);
        float width = xMain + mainW + 6 * k + unitW + pad;
        float rowH = segH + 14 * k * d;
        float y = pad * 0.7f;
        foreach (var c in comps)
        {
            float top = y + (rowH - segH) / 2;
            Lbl(c.Key, pad, Mid(top + segH / 2, _label!));
            if (_g != null)
            {
                // LCD camı: rakamların arkasında koyu bir pencere
                var win = new RectangleF(xMain - 6 * k, top - 5 * k, mainW + 12 * k, segH + 10 * k);
                using var wp = Rounded(win, 3 * k);
                using var wb = new SolidBrush(Color.FromArgb(_hasBg ? 80 : 130, Mix(_themeBg, Color.Black, 0.55f)));
                _g.FillPath(wb, wp);
            }
            string main = c.Key == "RAM" ? Num(c.Frac * 100) : c.Value;
            Seg7(main, xMain, top, segH, ((SolidBrush)c.Color).Color, 3);
            Text(DigitalUnit(c), unit, _dim, xMain + mainW + 6 * k, top + unit.Size * 0.74f);
            if (anySec && c.Key is "CPU" or "GPU" && c.Frac is float f)
            {
                Seg7(Num(f * 100), xSec, top + segH - segS, segS, ((SolidBrush)_fg).Color, 3);
                Text("%", unit, _dim, xSec + SegWidth(3, segS) + 3 * k, top + segH);
            }
            y += rowH;
        }
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(y + pad * 0.7f));
    }

    private string DigitalUnit(Comp c) => c.TempC != null ? TempUnit : c.Key == "RAM" ? "%" : c.Key == "FPS" ? "FPS" : c.Unit;

    // yedi bölme: a üst, b sağ üst, c sağ alt, d alt, e sol alt, f sol üst, g orta
    private static readonly byte[] SegMap = [0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F];

    private static float SegCell(float h) => h * 0.55f;
    private static float SegGap(float h) => h * 0.2f;
    private static float SegWidth(int cells, float h) => cells * SegCell(h) + (cells - 1) * SegGap(h);

    /// Rakamları sağa yaslı çizer; boş haneler sönük "8" olarak görünür (gerçek LCD gibi).
    private void Seg7(string text, float x, float y, float h, Color on, int cells)
    {
        if (_g == null) return;
        var glyphs = new List<(char C, bool Dot)>(6);
        foreach (char ch in text)
        {
            if (ch is ',' or '.' && glyphs.Count > 0) { glyphs[^1] = (glyphs[^1].C, true); continue; }
            glyphs.Add((ch, false));
        }
        while (glyphs.Count < cells) glyphs.Insert(0, (' ', false));
        float cw = SegCell(h), gap = SegGap(h), t = h * 0.13f;
        using var onB = new SolidBrush(on);
        using var ghB = new SolidBrush(Color.FromArgb(Math.Max(14, (int)on.A / 10), on));
        var pts = new PointF[6];
        for (int i = 0; i < glyphs.Count; i++)
        {
            float cx = x + i * (cw + gap);
            char c = glyphs[i].C;
            int bits = c is >= '0' and <= '9' ? SegMap[c - '0'] : c is '-' or '–' ? 0x40 : 0;
            for (int sg = 0; sg < 7; sg++)
            {
                SegPoly(sg, cx, y, cw, h, t, pts);
                _g.FillPolygon((bits >> sg & 1) != 0 ? onB : ghB, pts);
            }
            if (glyphs[i].Dot)
            {
                float ds = t * 1.15f;
                _g.FillRectangle(onB, cx + cw + gap / 2 - ds / 2, y + h - ds, ds, ds);
            }
        }
    }

    private static void SegPoly(int s, float x, float y, float w, float h, float t, PointF[] p)
    {
        float ht = t / 2, g = t * 0.2f, mid = y + h / 2;
        void Hor(float x0, float x1, float yy)
        {
            p[0] = new(x0, yy); p[1] = new(x0 + ht, yy - ht); p[2] = new(x1 - ht, yy - ht);
            p[3] = new(x1, yy); p[4] = new(x1 - ht, yy + ht); p[5] = new(x0 + ht, yy + ht);
        }
        void Ver(float xx, float y0, float y1)
        {
            p[0] = new(xx, y0); p[1] = new(xx + ht, y0 + ht); p[2] = new(xx + ht, y1 - ht);
            p[3] = new(xx, y1); p[4] = new(xx - ht, y1 - ht); p[5] = new(xx - ht, y0 + ht);
        }
        switch (s)
        {
            case 0: Hor(x + ht + g, x + w - ht - g, y + ht); break;
            case 1: Ver(x + w - ht, y + ht + g, mid - g); break;
            case 2: Ver(x + w - ht, mid + g, y + h - ht - g); break;
            case 3: Hor(x + ht + g, x + w - ht - g, y + h - ht); break;
            case 4: Ver(x + ht, mid + g, y + h - ht - g); break;
            case 5: Ver(x + ht, y + ht + g, mid - g); break;
            default: Hor(x + ht + g, x + w - ht - g, mid); break;
        }
        // LCD'lerdeki gibi hafif italik
        for (int i = 0; i < 6; i++) p[i].X += (y + h - p[i].Y) * 0.09f;
    }

    // ================= Büyük rakamlar: afiş gibi, iri ve ince sayılar =================

    private Size Poster(Snapshot s)
    {
        var comps = Comps(s).Where(c => c.Key != "NET").ToList();
        if (comps.Count == 0) return Message(new Snapshot { Ready = true }, NoData);
        float k = _k, d = _dens;
        Font giant = _giant!, small = _small!, unit = _unit!;
        float pad = 15 * k * (0.85f + 0.15f * d) * _pad;
        int cols = comps.Count == 1 ? 1 : 2;
        float cellW = 0;
        foreach (var c in comps)
        {
            cellW = Math.Max(cellW, W(c.Key == "RAM" ? "100" : Template(c), giant) + 4 * k + W(PosterUnit(c), small));
            cellW = Math.Max(cellW, PartsW(PosterSub(c)));
        }
        float colGap = 26 * k;
        float capG = giant.Size * 0.72f;
        float rowH = _label!.Size * 0.74f + 10 * k + capG + 11 * k + unit.Size * 0.74f;
        float rowGap = 16 * k * d;
        int rows = (comps.Count + cols - 1) / cols;
        float width = pad * 2 + cols * cellW + (cols - 1) * colGap;
        float height = pad * 2 + rows * rowH + (rows - 1) * rowGap;
        for (int i = 0; i < comps.Count; i++)
        {
            var c = comps[i];
            float x = pad + i % cols * (cellW + colGap);
            float y = pad + i / cols * (rowH + rowGap);
            float lb = y + _label.Size * 0.74f;
            Lbl(c.Key, x, lb);
            float gb = lb + 10 * k + capG;
            float vw = Run(x - giant.Size * 0.05f, gb, Align.Left, (c.Key == "RAM" ? Num(c.Frac * 100) : c.Value, giant, c.Color));
            // birim büyük rakamın üst hizasında
            Text(PosterUnit(c), small, _dim, x - giant.Size * 0.05f + vw + 4 * k, gb - capG + small.Size * 0.72f);
            Run(x, gb + 11 * k + unit.Size * 0.74f, Align.Left, PosterSub(c));
        }
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(height));
    }

    private string PosterUnit(Comp c) => c.TempC != null ? TempUnit : c.Key == "RAM" ? "%" : c.Key == "FPS" ? "fps" : c.Unit;

    private (string, Font, Brush)[] PosterSub(Comp c)
    {
        var parts = new List<(string, Font, Brush)>(6);
        if (c.Sub.Length > 0) parts.Add((c.Sub, _unit!, c.Key is "CPU" or "GPU" ? _fg : _dim));
        foreach (var p in ExtrasParts(c, _unit!, 2))
        {
            if (parts.Count > 0 && p.Item3 == _fg && parts.Count == 1) parts.Add(("   ", _unit!, _dim));
            parts.Add(p);
        }
        return [.. parts];
    }

    private float PartsW((string, Font, Brush)[] parts)
    {
        float w = 0;
        foreach (var p in parts) w += W(p.Item1, p.Item2);
        return w;
    }

    // ================= Terminal: düz yazı, karakterlerle çizilmiş çubuklar =================

    private Size Terminal(Snapshot s)
    {
        var comps = Comps(s);
        if (comps.Count == 0) return Message(new Snapshot { Ready = true }, NoData);
        float k = _k, d = _dens;
        Font f = _small!;
        float pad = 11 * k * _pad;
        float ch = W("0", f);
        float lineH = f.Size * 1.5f * (0.8f + 0.2f * d);
        const int barN = 10;
        float xVal = pad + ch * 5, xBar = xVal + ch * 8, xPct = xBar + ch * (barN + 3), xExt = xPct + ch * 5;
        float extW = 0;
        foreach (var c in comps) extW = Math.Max(extW, W(TermExtra(c), f));
        float width = xExt + extW + pad;
        float y = pad * 0.8f;
        Text("> sensors", f, _faint, pad, y + lineH * 0.72f);
        y += lineH;
        foreach (var c in comps)
        {
            float b = y + lineH * 0.72f;
            Text(LabelText(c.Key), f, LabelBrush(c.Key), pad, b);
            if (c.Key == "NET")
                Run(xVal, b, Align.Left, (c.Pre + c.Value, f, _fg), (c.Unit, f, _dim), ("   " + c.Sub, f, _dim));
            else
            {
                if (c.Key != "RAM")
                    Run(xBar - ch * 2, b, Align.Right, (c.Value, f, c.Color), (c.TempC != null ? (_st.TempSymbol == 1 ? "°" : TempUnit) : "", f, _dim));
                if (c.Frac is float fr)
                {
                    int n = (int)MathF.Round(Math.Clamp(fr, 0, 1) * barN);
                    Run(xBar, b, Align.Left, ("[", f, _faint), (new string('#', n), f, BarFor(fr)),
                        (new string('.', barN - n), f, _faint), ("]", f, _faint));
                    if (c.Key != "FPS") Run(xExt - ch, b, Align.Right, (Pct(fr * 100), f, _fg));
                }
                string ext = TermExtra(c);
                if (ext.Length > 0) Text(ext, f, _dim, xExt, b);
            }
            y += lineH;
        }
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(y + pad * 0.6f));
    }

    private string TermExtra(Comp c)
    {
        if (c.Key == "NET") return "";
        if (c.Extras.Count == 0) return c.Key is "CPU" or "GPU" ? "" : c.Short;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < Math.Min(2, c.Extras.Count); i++)
        {
            if (i > 0) sb.Append("  ");
            sb.Append(c.Extras[i].V).Append(c.Extras[i].U);
        }
        return sb.ToString();
    }

    // ================= Noktalar: etiketsiz, renkli noktalı küçük liste =================

    private Size Dots(Snapshot s)
    {
        var comps = Comps(s);
        if (comps.Count == 0) return Message(new Snapshot { Ready = true }, NoData);
        float k = _k, d = _dens;
        Font small = _small!;
        float pad = 7 * k * _pad, dot = 5.5f * k;
        float lineH = small.Size * 1.5f * (0.8f + 0.2f * d);
        float valW = 0;
        foreach (var c in comps) valW = Math.Max(valW, PartsW(DotParts(c)));
        float width = pad * 2 + dot + 7 * k + valW;
        float y = pad;
        foreach (var c in comps)
        {
            float b = y + lineH * 0.72f;
            float cy = b - small.Size * 0.36f;
            if (_g != null)
            {
                if (_fx > 0) _g.FillEllipse(_shade, pad + _shadowOff, cy - dot / 2 + _shadowOff, dot, dot);
                _g.FillEllipse(GroupBrush(c), pad, cy - dot / 2, dot, dot);
            }
            Run(pad + dot + 7 * k, b, Align.Left, DotParts(c));
            y += lineH;
        }
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(y + pad));
    }

    private (string, Font, Brush)[] DotParts(Comp c)
    {
        if (c.TempC != null) return [(c.Value, _small!, c.Color), ("°", _unit!, _dim)];
        if (c.Key == "FPS") return [(c.Value, _small!, c.Color), (" fps", _unit!, _dim)];
        return ValueParts(c, _small!, _unit!);
    }

    // ================= İkili: işlemci ve ekran kartı iki büyük kutuda =================

    private Size Duo(Snapshot s)
    {
        var comps = Comps(s);
        if (comps.Count == 0) return Message(new Snapshot { Ready = true }, NoData);
        var big = comps.Where(c => c.Key is "CPU" or "GPU").ToList();
        var rest = comps.Where(c => c.Key is not ("CPU" or "GPU")).ToList();
        float k = _k, d = _dens;
        Font giant = _giant!, small = _small!, unit = _unit!;
        float pad = 8 * k * _pad, gap = 7 * k, ip = 11 * k;
        float capG = giant.Size * 0.72f;
        float tileW = 150 * k;
        foreach (var c in big)
            tileW = Math.Max(tileW, ip * 2 + W("100", giant) + W(TempUnit, small) + 14 * k + Math.Max(W(c.Sub, small), ExtrasW(c, unit, 1)));
        float sparkH = 24 * k * (0.8f + 0.2f * d);
        float tileH = ip + _label!.Size * 0.74f + 11 * k + capG + 12 * k + BarThickness + 9 * k + sparkH + ip;
        int n = big.Count;
        float stripW = 0;
        foreach (var c in rest) stripW += LabelW(c.Key) + 6 * k + ValueSlot(c, small, unit) + 18 * k;
        if (rest.Count > 0) stripW -= 18 * k;
        if (n > 0) tileW = Math.Max(tileW, (stripW - (n - 1) * gap) / n);
        float tilesW = n > 0 ? n * tileW + (n - 1) * gap : 0;
        float width = pad * 2 + Math.Max(tilesW, stripW);
        float y = pad;
        using var tileBrush = _g == null ? null :
            new SolidBrush(_hasBg ? Color.FromArgb(14, _fg.Color) : Color.FromArgb(150, _themeBg));
        for (int i = 0; i < n; i++)
        {
            var c = big[i];
            float x = pad + i * (tileW + gap);
            var r = new RectangleF(x, y, tileW, tileH);
            if (_g != null)
                using (var tp = Rounded(r, Math.Min(_st.Radius * k, 10 * k)))
                    _g.FillPath(tileBrush!, tp);
            float lb = y + ip + _label.Size * 0.74f;
            float lw = Lbl(c.Key, x + ip, lb);
            if (c.Name.Length > 0)
                Text(Ellipsize(c.Name, unit, tileW - ip * 2 - lw - 7 * k), unit, _faint, x + ip + lw + 7 * k, lb);
            float gb = lb + 11 * k + capG;
            float gx = x + ip - giant.Size * 0.04f;
            float vw = Run(gx, gb, Align.Left, (c.Value, giant, c.Color));
            Text(TempUnit, small, _dim, gx + vw + 3 * k, gb - capG + small.Size * 0.72f);
            if (c.Sub.Length > 0) Run(x + tileW - ip, gb - capG + small.Size * 0.72f, Align.Right, (c.Sub, small, _fg));
            if (c.Extras.Count > 0) Run(x + tileW - ip, gb, Align.Right, ExtrasParts(c, unit, 1));
            float by = gb + 12 * k;
            if (c.Frac is float f) DrawBar(x + ip, by, tileW - ip * 2, BarThickness, f, BarFor(f));
            SparkSeries(new RectangleF(x + ip, by + BarThickness + 9 * k, tileW - ip * 2, sparkH), c.Series, MetricKind.Temp, CompColor(c));
        }
        if (n > 0) y += tileH + (rest.Count > 0 ? 10 * k : 0);
        if (rest.Count > 0)
        {
            float b = y + small.Size * 0.8f;
            float x = pad;
            foreach (var c in rest)
            {
                x += Lbl(c.Key, x, b) + 6 * k;
                Run(x, b, Align.Left, ValueParts(c, small, unit));
                x += ValueSlot(c, small, unit) + 18 * k;
            }
            y = b + 4 * k;
        }
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(y + pad));
    }

    // ================= Dalgalar: değerin arkasında son okumaların dalgası =================

    private Size Waves(Snapshot s)
    {
        var comps = Comps(s);
        if (comps.Count == 0) return Message(new Snapshot { Ready = true }, NoData);
        float k = _k, d = _dens;
        Font big = _big!, unit = _unit!;
        float pad = 8 * k * _pad, gap = 5 * k * d;
        float rowH = 42 * k * (0.8f + 0.2f * d);
        float leftW = 0, valW = 0;
        foreach (var c in comps)
        {
            leftW = Math.Max(leftW, Math.Max(LabelW(c.Key), W(c.Short, unit)));
            valW = Math.Max(valW, ValueSlot(c, big, unit));
        }
        float rowW = Math.Max(226 * k, 11 * k + leftW + 36 * k + valW + 11 * k);
        float rad = Math.Min(_st.Radius * k, 9 * k);
        float y = pad;
        foreach (var c in comps)
        {
            var r = new RectangleF(pad, y, rowW, rowH);
            if (_g != null)
            {
                using var tp = Rounded(r, rad);
                using (var tb = new SolidBrush(_hasBg ? Color.FromArgb(13, _fg.Color) : Color.FromArgb(150, _themeBg)))
                    _g.FillPath(tb, tp);
                var state = _g.Save();
                _g.SetClip(tp);
                SparkSeries(new RectangleF(r.X, r.Y + rowH * 0.28f, r.Width, rowH * 0.72f), c.Series, c.Kind, CompColor(c),
                    fillAlpha: 64, lineW: 1.6f * k, baseline: false, fadeLeft: 0.42f);
                _g.Restore(state);
            }
            float lb = r.Y + 9 * k + _label!.Size * 0.74f;
            Lbl(c.Key, r.X + 11 * k, lb);
            if (c.Short.Length > 0) Text(c.Short, unit, _dim, r.X + 11 * k, lb + 5 * k + unit.Size * 0.74f);
            Run(r.Right - 11 * k, Mid(r.Y + rowH / 2, big), Align.Right, ValueParts(c, big, unit));
            y += rowH + gap;
        }
        return new Size((int)Math.Ceiling(rowW + pad * 2), (int)Math.Ceiling(y - gap + pad));
    }
}
