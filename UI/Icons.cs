using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace ShowMyTemps.UI;

/// Lucide ikonlarını (24×24, 2px çizgi, yuvarlak uçlar) GDI+ ile çizer.
/// SVG yol verisi bir kez ayrıştırılıp GraphicsPath olarak önbelleğe alınır.
internal static partial class Icons
{
    private static readonly Dictionary<string, GraphicsPath> Cache = [];

    public static bool Has(string name) => Data.ContainsKey(name);

    /// İkonu verilen kareye sığdırarak çizer. stroke: 24'lük ızgaradaki çizgi kalınlığı.
    public static void Draw(Graphics g, string name, RectangleF r, Color color, float stroke = 2f)
    {
        var src = Get(name);
        if (src == null || r.Width <= 0 || r.Height <= 0) return;
        float s = Math.Min(r.Width, r.Height) / 24f;
        using var path = (GraphicsPath)src.Clone();
        using (var m = new Matrix())
        {
            m.Translate(r.X + (r.Width - 24 * s) / 2, r.Y + (r.Height - 24 * s) / 2);
            m.Scale(s, s);
            path.Transform(m);
        }
        var oldSmooth = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color, Math.Max(1f, stroke * s))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        g.DrawPath(pen, path);
        g.SmoothingMode = oldSmooth;
    }

    /// Menüler için hazır bitmap (çağıran dispose eder).
    public static Bitmap Bitmap(string name, int size, Color color, float stroke = 2f)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        Draw(g, name, new RectangleF(0, 0, size, size), color, stroke);
        return bmp;
    }

    private static GraphicsPath? Get(string name)
    {
        if (Cache.TryGetValue(name, out var p)) return p;
        if (!Data.TryGetValue(name, out var body)) return null;
        p = new GraphicsPath();
        foreach (var line in body.Split('\n'))
        {
            int sp = line.IndexOf(' ');
            if (sp < 0) continue;
            string kind = line[..sp], rest = line[(sp + 1)..];
            try
            {
                switch (kind)
                {
                    case "p": SvgPath.Append(p, rest); break;
                    case "c":
                    {
                        var n = Nums(rest);
                        p.StartFigure();
                        p.AddEllipse(n[0] - n[2], n[1] - n[2], n[2] * 2, n[2] * 2);
                        break;
                    }
                    case "e":
                    {
                        var n = Nums(rest);
                        p.StartFigure();
                        p.AddEllipse(n[0] - n[2], n[1] - n[3], n[2] * 2, n[3] * 2);
                        break;
                    }
                    case "r":
                    {
                        var n = Nums(rest);
                        AddRoundRect(p, n[0], n[1], n[2], n[3], n[4], n[5]);
                        break;
                    }
                    case "l":
                    {
                        var n = Nums(rest);
                        p.StartFigure();
                        p.AddLine(n[0], n[1], n[2], n[3]);
                        break;
                    }
                    case "pl":
                    case "pg":
                    {
                        var n = Nums(rest);
                        var pts = new PointF[n.Length / 2];
                        for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(n[i * 2], n[i * 2 + 1]);
                        p.StartFigure();
                        p.AddLines(pts);
                        if (kind == "pg") p.CloseFigure();
                        break;
                    }
                }
            }
            catch { /* bozuk bir öğe tüm ikonu düşürmesin */ }
        }
        Cache[name] = p;
        return p;
    }

    private static void AddRoundRect(GraphicsPath p, float x, float y, float w, float h, float rx, float ry)
    {
        p.StartFigure();
        rx = Math.Min(rx, w / 2);
        ry = Math.Min(ry, h / 2);
        if (rx <= 0 || ry <= 0)
        {
            p.AddRectangle(new RectangleF(x, y, w, h));
            return;
        }
        p.AddArc(x, y, rx * 2, ry * 2, 180, 90);
        p.AddArc(x + w - rx * 2, y, rx * 2, ry * 2, 270, 90);
        p.AddArc(x + w - rx * 2, y + h - ry * 2, rx * 2, ry * 2, 0, 90);
        p.AddArc(x, y + h - ry * 2, rx * 2, ry * 2, 90, 90);
        p.CloseFigure();
    }

    private static float[] Nums(string s)
    {
        var t = new SvgPath.Tokenizer(s);
        var list = new List<float>(8);
        while (t.TryNumber(out float v)) list.Add(v);
        return [.. list];
    }
}

/// SVG "d" yol verisi ayrıştırıcısı: M L H V C S Q T A Z (büyük/küçük harf).
internal static class SvgPath
{
    internal ref struct Tokenizer(string s)
    {
        private readonly string _s = s;
        private int _i;

        private void SkipSep()
        {
            while (_i < _s.Length && (char.IsWhiteSpace(_s[_i]) || _s[_i] == ',')) _i++;
        }

        public bool AtCommand(out char c)
        {
            SkipSep();
            c = _i < _s.Length ? _s[_i] : '\0';
            return _i < _s.Length && char.IsLetter(c) && c is not ('e' or 'E');
        }

        public void Advance() => _i++;
        public bool End { get { SkipSep(); return _i >= _s.Length; } }

        public bool TryNumber(out float v)
        {
            SkipSep();
            v = 0;
            int start = _i;
            if (_i < _s.Length && (_s[_i] == '-' || _s[_i] == '+')) _i++;
            bool dot = false, digits = false;
            while (_i < _s.Length)
            {
                char c = _s[_i];
                if (char.IsDigit(c)) { digits = true; _i++; }
                else if (c == '.' && !dot) { dot = true; _i++; }
                else break;
            }
            if (digits && _i < _s.Length && (_s[_i] == 'e' || _s[_i] == 'E'))
            {
                int save = _i;
                _i++;
                if (_i < _s.Length && (_s[_i] == '-' || _s[_i] == '+')) _i++;
                if (_i < _s.Length && char.IsDigit(_s[_i])) { while (_i < _s.Length && char.IsDigit(_s[_i])) _i++; }
                else _i = save;
            }
            if (!digits) { _i = start; return false; }
            v = float.Parse(_s.AsSpan(start, _i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            return true;
        }

        /// Yay bayrakları tek karakterdir ve ayraçsız yazılabilir ("a2 2 0 011 1").
        public bool TryFlag(out bool f)
        {
            SkipSep();
            f = false;
            if (_i < _s.Length && (_s[_i] == '0' || _s[_i] == '1'))
            {
                f = _s[_i] == '1';
                _i++;
                return true;
            }
            return false;
        }
    }

    public static void Append(GraphicsPath path, string d)
    {
        var t = new Tokenizer(d);
        PointF cur = default, start = default, lastCtrl = default;
        char prev = '\0', cmd = '\0';
        var pts = new List<PointF>();
        path.StartFigure();

        void FlushLine()
        {
            // biriken L noktalarını tek seferde ekle
            if (pts.Count >= 2) path.AddLines(pts.ToArray());
            pts.Clear();
        }

        while (!t.End)
        {
            if (t.AtCommand(out char c)) { cmd = c; t.Advance(); }
            else if (cmd == '\0') break;
            bool rel = char.IsLower(cmd);
            float ox = rel ? cur.X : 0, oy = rel ? cur.Y : 0;

            switch (char.ToUpperInvariant(cmd))
            {
                case 'M':
                {
                    if (!t.TryNumber(out float x) || !t.TryNumber(out float y)) return;
                    FlushLine();
                    path.StartFigure();
                    cur = start = new PointF(ox + x, oy + y);
                    pts.Add(cur);
                    cmd = rel ? 'l' : 'L'; // ardışık koordinatlar çizgi sayılır
                    prev = 'M';
                    continue;
                }
                case 'L':
                {
                    if (!t.TryNumber(out float x) || !t.TryNumber(out float y)) return;
                    if (pts.Count == 0) pts.Add(cur);
                    cur = new PointF(ox + x, oy + y);
                    pts.Add(cur);
                    break;
                }
                case 'H':
                {
                    if (!t.TryNumber(out float x)) return;
                    if (pts.Count == 0) pts.Add(cur);
                    cur = new PointF(ox + x, cur.Y);
                    pts.Add(cur);
                    break;
                }
                case 'V':
                {
                    if (!t.TryNumber(out float y)) return;
                    if (pts.Count == 0) pts.Add(cur);
                    cur = new PointF(cur.X, oy + y);
                    pts.Add(cur);
                    break;
                }
                case 'C':
                {
                    if (!t.TryNumber(out float x1) || !t.TryNumber(out float y1) || !t.TryNumber(out float x2) ||
                        !t.TryNumber(out float y2) || !t.TryNumber(out float x) || !t.TryNumber(out float y)) return;
                    FlushLine();
                    var c1 = new PointF(ox + x1, oy + y1);
                    var c2 = new PointF(ox + x2, oy + y2);
                    var end = new PointF(ox + x, oy + y);
                    path.AddBezier(cur, c1, c2, end);
                    lastCtrl = c2;
                    cur = end;
                    break;
                }
                case 'S':
                {
                    if (!t.TryNumber(out float x2) || !t.TryNumber(out float y2) ||
                        !t.TryNumber(out float x) || !t.TryNumber(out float y)) return;
                    FlushLine();
                    var c1 = char.ToUpperInvariant(prev) is 'C' or 'S'
                        ? new PointF(2 * cur.X - lastCtrl.X, 2 * cur.Y - lastCtrl.Y) : cur;
                    var c2 = new PointF(ox + x2, oy + y2);
                    var end = new PointF(ox + x, oy + y);
                    path.AddBezier(cur, c1, c2, end);
                    lastCtrl = c2;
                    cur = end;
                    break;
                }
                case 'Q':
                {
                    if (!t.TryNumber(out float x1) || !t.TryNumber(out float y1) ||
                        !t.TryNumber(out float x) || !t.TryNumber(out float y)) return;
                    FlushLine();
                    var q = new PointF(ox + x1, oy + y1);
                    var end = new PointF(ox + x, oy + y);
                    AddQuad(path, cur, q, end);
                    lastCtrl = q;
                    cur = end;
                    break;
                }
                case 'T':
                {
                    if (!t.TryNumber(out float x) || !t.TryNumber(out float y)) return;
                    FlushLine();
                    var q = char.ToUpperInvariant(prev) is 'Q' or 'T'
                        ? new PointF(2 * cur.X - lastCtrl.X, 2 * cur.Y - lastCtrl.Y) : cur;
                    var end = new PointF(ox + x, oy + y);
                    AddQuad(path, cur, q, end);
                    lastCtrl = q;
                    cur = end;
                    break;
                }
                case 'A':
                {
                    if (!t.TryNumber(out float rx) || !t.TryNumber(out float ry) || !t.TryNumber(out float rot) ||
                        !t.TryFlag(out bool large) || !t.TryFlag(out bool sweep) ||
                        !t.TryNumber(out float x) || !t.TryNumber(out float y)) return;
                    FlushLine();
                    var end = new PointF(ox + x, oy + y);
                    AddArc(path, cur, end, rx, ry, rot, large, sweep);
                    cur = end;
                    break;
                }
                case 'Z':
                {
                    if (pts.Count == 0) pts.Add(cur);
                    pts.Add(start);
                    FlushLine();
                    path.CloseFigure();
                    cur = start;
                    prev = 'Z';
                    cmd = '\0';
                    continue;
                }
                default:
                    return;
            }
            prev = cmd;
        }
        FlushLine();
    }

    private static void AddQuad(GraphicsPath p, PointF a, PointF q, PointF b)
    {
        var c1 = new PointF(a.X + 2f / 3 * (q.X - a.X), a.Y + 2f / 3 * (q.Y - a.Y));
        var c2 = new PointF(b.X + 2f / 3 * (q.X - b.X), b.Y + 2f / 3 * (q.Y - b.Y));
        p.AddBezier(a, c1, c2, b);
    }

    /// SVG uç nokta yayını merkez parametreli yaya çevirip ≤90° Bézier parçalarına böler (SVG 1.1 F.6).
    private static void AddArc(GraphicsPath p, PointF a, PointF b, float rx, float ry, float rotDeg, bool large, bool sweep)
    {
        if (a == b) return;
        rx = Math.Abs(rx);
        ry = Math.Abs(ry);
        if (rx < 1e-6f || ry < 1e-6f) { p.AddLine(a, b); return; }

        double phi = rotDeg * Math.PI / 180, cos = Math.Cos(phi), sin = Math.Sin(phi);
        double dx = (a.X - b.X) / 2.0, dy = (a.Y - b.Y) / 2.0;
        double x1 = cos * dx + sin * dy, y1 = -sin * dx + cos * dy;

        double rxs = rx * rx, rys = ry * ry;
        double lambda = x1 * x1 / rxs + y1 * y1 / rys;
        if (lambda > 1)
        {
            double sq = Math.Sqrt(lambda);
            rx = (float)(rx * sq); ry = (float)(ry * sq);
            rxs = rx * rx; rys = ry * ry;
        }

        double num = rxs * rys - rxs * y1 * y1 - rys * x1 * x1;
        double den = rxs * y1 * y1 + rys * x1 * x1;
        double coef = Math.Sqrt(Math.Max(0, num / den)) * (large == sweep ? -1 : 1);
        double cxp = coef * rx * y1 / ry, cyp = -coef * ry * x1 / rx;
        double cx = cos * cxp - sin * cyp + (a.X + b.X) / 2.0;
        double cy = sin * cxp + cos * cyp + (a.Y + b.Y) / 2.0;

        static double Angle(double ux, double uy, double vx, double vy)
        {
            double ang = Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
            return ang;
        }

        double th1 = Angle(1, 0, (x1 - cxp) / rx, (y1 - cyp) / ry);
        double dth = Angle((x1 - cxp) / rx, (y1 - cyp) / ry, (-x1 - cxp) / rx, (-y1 - cyp) / ry);
        if (!sweep && dth > 0) dth -= 2 * Math.PI;
        else if (sweep && dth < 0) dth += 2 * Math.PI;

        int segs = (int)Math.Ceiling(Math.Abs(dth) / (Math.PI / 2));
        double delta = dth / segs;
        double kappa = 4.0 / 3.0 * Math.Tan(delta / 4);
        double t = th1;
        PointF from = a;
        for (int i = 0; i < segs; i++)
        {
            double t2 = t + delta;
            double c1x = Math.Cos(t) - kappa * Math.Sin(t), c1y = Math.Sin(t) + kappa * Math.Cos(t);
            double c2x = Math.Cos(t2) + kappa * Math.Sin(t2), c2y = Math.Sin(t2) - kappa * Math.Cos(t2);
            PointF Map(double ux, double uy) => new(
                (float)(cx + cos * rx * ux - sin * ry * uy),
                (float)(cy + sin * rx * ux + cos * ry * uy));
            var to = i == segs - 1 ? b : Map(Math.Cos(t2), Math.Sin(t2));
            p.AddBezier(from, Map(c1x, c1y), Map(c2x, c2y), to);
            from = to;
            t = t2;
        }
    }
}
