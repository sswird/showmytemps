using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;

namespace ShowMyTemps;

/// Overlay'in tüm çizimi. Önce g=null ile yerleşim/ölçü hesaplanır, sonra aynı kod gerçek
/// Graphics ile çizer; böylece boyut ve çizim asla birbirinden kopmaz.
/// Hem gerçek overlay hem de ayar penceresindeki önizleme bu sınıfı kullanır.
internal sealed partial class Renderer : IDisposable
{
    private enum Align { Left, Right, Center }

    // ayar penceresiyle aynı Türkçe biçim: 4,85 GHz · %38
    private static readonly NumberFormatInfo Inv = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };
    private static bool s_pctAfter; // 38% (yoksa Türkçe yazımla %38)

    private readonly SolidBrush _fg = new(Color.White), _dim = new(Color.White), _faint = new(Color.White),
        _warm = new(Color.White), _hot = new(Color.White), _bar = new(Color.White),
        _track = new(Color.White), _bg = new(Color.White),
        _shade = new(Color.FromArgb(150, 0, 0, 0));
    private readonly Pen _border = new(Color.White), _borderLoose = new(Color.White);

    private readonly StringFormat _fmt;
    private readonly Bitmap _mBmp = new(1, 1);
    private readonly Graphics _mg;

    private Font? _label, _name, _big, _small, _unit, _huge, _titleFont;
    private float _aLabel, _aName, _aBig, _aSmall, _aUnit, _aHuge;
    private string _fontKey = "", _colorKey = "";
    private float _slotTemp, _slotPct, _slotRate, _slotFps;

    private Settings _st = new();

    /// Grafik düzeninin okuduğu geçmiş (null ise eğri çizilmez).
    public History? History { get; set; }
    private float _k = 1, _dens = 1, _shadowOff, _pad = 1;
    private bool _shadow, _hasBg, _hasBorder, _sep, _valueHeat;
    private int _fx, _lblMode; // yazı efekti: 0 yok, 1 gölge, 2 kontur · etiket rengi: 0 tema, 1 bileşen, 2 özel
    private Color _themeBg, _themeHot, _themeFg;
    private readonly SolidBrush _hotNow = new(Color.Red), _heat = new(Color.White), _lblCustom = new(Color.White);
    private readonly SolidBrush _gCpu = new(Color.White), _gGpu = new(Color.White), _gRam = new(Color.White),
        _gDisk = new(Color.White), _gNet = new(Color.White), _gFps = new(Color.White);
    private readonly Pen _outline = new(Color.Black) { LineJoin = LineJoin.Round };
    private readonly SolidBrush?[] _heatCache = new SolidBrush?[33];
    private readonly Dictionary<(string, Font, int), (Bitmap bmp, int pad)> _outlined = [];

    /// 0..1 nabız fazı: kırmızı sınırı geçen değerler bu fazla parlayıp söner (overlay çizerken verir).
    public float Pulse { get; set; }

    /// Son çizimde kırmızı sınırı geçen bir değer var mıydı (varsa overlay nabız için çizmeye devam eder).
    public bool HasHot { get; private set; }

    /// Panel gölgesi için her kenara eklenen boşluk.
    public int ShadowMargin => _st.PanelShadow && _st.ShadowStrength > 0 && (_hasBg || _st.PanelStyle == 2)
        ? (int)MathF.Ceiling(12 * _k) : 0;

    // yerleşim durumu
    private Graphics? _g;
    private float _y, _x, _P, _C, _C2, _R;

    public Renderer()
    {
        _fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
        _fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
        _mg = Graphics.FromImage(_mBmp);
        Prepare(_mg);
    }

    public static void Prepare(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        // HighQuality gama düzeltmeli karıştırma yapar ve saydam dolguları ~10 kat yavaşlatır
        // (gölgeli bir kare 41 ms'den 3,6 ms'ye iniyor); görünür bir fark yok.
        g.CompositingQuality = CompositingQuality.HighSpeed;
    }

    // ================= yapılandırma =================

    public void Configure(float k, Settings st)
    {
        _st = st;
        _k = k;
        // sayı biçimi: tüm çizimler aynı iş parçacığında ve Configure'dan hemen sonra yapılır
        Inv.NumberDecimalSeparator = st.DecimalDot ? "." : ",";
        Inv.NumberGroupSeparator = st.DecimalDot ? "," : ".";
        s_pctAfter = st.PercentAfter;
        _dens = st.Density switch { 0 => 0.78f, 2 => 1.22f, _ => 1f };
        var th = Theme.Get(st.Theme);

        string family = string.IsNullOrWhiteSpace(st.Font) ? th.Font : st.Font;
        float vs = st.ValueSize / 100f, ls = st.LabelSize / 100f;
        string fontKey = string.Create(Inv, $"{k:0.####}|{family}|{vs:0.##}|{ls:0.##}|{st.ValueWeight}");
        if (fontKey != _fontKey)
        {
            _fontKey = fontKey;
            ClearOutlined();
            DisposeFonts();
            bool bigBold = st.ValueWeight != 2, smallBold = st.ValueWeight == 1;
            _label = Fonts.Make(family, true, 10f * k * ls);
            _name = Fonts.Make(family, false, 11f * k);
            _big = Fonts.Make(family, bigBold, 17f * k * vs);
            _small = Fonts.Make(family, smallBold, 12.5f * k * vs);
            _unit = Fonts.Make(family, false, 10f * k * (0.55f + 0.45f * vs));
            _huge = Fonts.Make(family, bigBold, 24f * k * vs);
            _titleFont = Fonts.Make(family, true, 12f * k);
            _giant = Fonts.Make(family, st.ValueWeight == 1, 40f * k * vs);
            _aLabel = Ascent(_label); _aName = Ascent(_name); _aBig = Ascent(_big);
            _aSmall = Ascent(_small); _aUnit = Ascent(_unit); _aHuge = Ascent(_huge); _aGiant = Ascent(_giant);

            _slotTemp = W("100", _small) + W("°", _unit);
            _slotPct = W("%100", _small);
            _slotRate = W("99.9", _small) + W(" MB/s", _unit);
            _slotFps = W("999", _small);
        }

        string colorKey = string.Create(Inv,
            $"{th.Id}|{st.Background}|{st.Accent}|{st.Border}|{st.BorderWidth}|{st.BorderColor}|{st.BgColor}|{st.ValueColor}|{st.LabelColor}|{k:0.###}");
        if (colorKey != _colorKey)
        {
            _colorKey = colorKey;
            var baseBg = Theme.FromHex(st.BgColor) ?? th.Bg;
            _fg.Color = Theme.FromHex(st.ValueColor) ?? th.Fg;
            _valueHeat = st.ValueColor == "heat";
            _dim.Color = th.Dim; _faint.Color = th.Faint;
            _warm.Color = th.Warm; _hot.Color = th.Hot; _track.Color = th.Track;
            _bar.Color = Theme.FromHex(st.Accent) is Color acc ? Color.FromArgb(235, acc) : th.Bar;
            _themeBg = baseBg;
            _themeHot = th.Hot;
            _themeFg = th.Fg;
            int alpha = (int)Math.Round(st.Background * 2.55);
            _bg.Color = Color.FromArgb(alpha, baseBg);
            _border.Color = st.BorderColor == "accent" ? Color.FromArgb(210, _bar.Color)
                : Theme.FromHex(st.BorderColor) is Color bc ? Color.FromArgb(210, bc) : th.Border;
            _border.Width = (st.BorderWidth == 2 ? 2f : 1f) * Math.Max(1f, MathF.Round(k));
            _borderLoose.Color = Color.FromArgb(90, th.Fg);
            _hasBg = alpha > 0;
            _hasBorder = st.Border && _border.Color.A > 0 && (alpha > 0 || st.BorderColor.Length > 0);

            // etiket rengi
            _lblMode = st.LabelColor == "groups" ? 1 : Theme.FromHex(st.LabelColor) != null ? 2 : 0;
            if (_lblMode == 2) _lblCustom.Color = Theme.FromHex(st.LabelColor)!.Value;
            bool lightBg = alpha > 120 && baseBg.GetBrightness() > 0.6f;
            Color G(int r, int g, int b) => lightBg ? Mix(Color.FromArgb(r, g, b), Color.Black, 0.38f) : Color.FromArgb(r, g, b);
            _gCpu.Color = G(104, 172, 255); _gGpu.Color = G(122, 214, 122); _gRam.Color = G(196, 152, 255);
            _gDisk.Color = G(255, 190, 92); _gNet.Color = G(88, 214, 200); _gFps.Color = G(255, 214, 84);

            // açık renk yazının gölgesi/konturu koyu, koyu yazınınki açık olsun
            bool darkText = th.Fg.GetBrightness() < 0.45f;
            _shade.Color = darkText ? Color.FromArgb(150, 255, 255, 255) : Color.FromArgb(150, 0, 0, 0);
            _outline.Color = darkText ? Color.FromArgb(200, 255, 255, 255) : Color.FromArgb(190, 0, 0, 0);
            foreach (var hb in _heatCache) hb?.Dispose();
            Array.Clear(_heatCache);
            ClearOutlined();
        }

        _fx = st.TextFx;
        _shadow = _fx == 1;
        _shadowOff = Math.Max(1f, MathF.Round(k));
        float ow = Math.Max(1.6f, 1.9f * k);
        if (Math.Abs(_outline.Width - ow) > 0.01f) { _outline.Width = ow; ClearOutlined(); }
        _pad = st.Padding / 100f;
        _sep = st.Separators;
        _hotNow.Color = st.HotPulse ? Mix(_themeHot, Color.White, 0.55f * Pulse) : _themeHot;
    }

    private static Color Mix(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    /// Isı rengi: düşük değer yeşilimsi, orta sarı, yüksek kırmızı.
    private static Color HeatColor(float f)
    {
        f = Math.Clamp(f, 0, 1);
        Color a = Color.FromArgb(235, 96, 200, 140), b = Color.FromArgb(235, 236, 200, 82),
              c = Color.FromArgb(235, 242, 140, 70), d = Color.FromArgb(235, 240, 82, 78);
        // normal değerler belirgin yeşil kalsın; sarıya sınıra yaklaşırken, kırmızıya sınırı geçince döner
        return f < 0.35f ? a : f < 0.6f ? Mix(a, b, (f - 0.35f) / 0.25f) :
               f < 0.82f ? Mix(b, c, (f - 0.6f) / 0.22f) : Mix(c, d, (f - 0.82f) / 0.18f);
    }

    private bool HeatMode => _st.Accent == "heat";

    /// Çubuk rengi: ısı modunda değere göre, yoksa tema/çubuk rengi.
    private Brush BarFor(float fraction)
    {
        if (!HeatMode) return _bar;
        _heat.Color = HeatColor(fraction);
        return _heat;
    }

    /// Sıcaklığı sınırlara göre 0..1 ısıya çevirir (sarı sınırın altı serin, kırmızının üstü tam kırmızı).
    private static float TempHeat(float c, int warn, int hot) =>
        c < warn ? 0.5f * c / Math.Max(1, warn) : c < hot ? 0.55f + 0.3f * (c - warn) / Math.Max(1, hot - warn) : 1f;

    private Brush FpsBrush(float fps) => fps < 30 ? _hotNow : fps < 50 ? _warm : _fg;

    /// Isı rengi fırçası; 32 basamağa yuvarlanıp saklanır.
    private SolidBrush HeatBrush(float f)
    {
        int i = (int)MathF.Round(Math.Clamp(f, 0, 1) * 32);
        return _heatCache[i] ??= new SolidBrush(HeatColor(i / 32f));
    }

    /// Bölüm etiketinin rengi: tema, bileşene göre ya da özel renk.
    private Brush LabelBrush(string key)
    {
        if (_lblMode == 0) return _dim;
        if (_lblMode == 2) return _lblCustom;
        return key switch
        {
            "CPU" => _gCpu,
            "GPU" or "VRAM" or "FAN" => _gGpu,
            "RAM" => _gRam,
            "DISK" => _gDisk,
            "NET" or "↓" or "↑" => _gNet,
            "FPS" => _gFps,
            _ => _dim,
        };
    }

    /// Kullanıcının verdiği etiket adı ("CPU" -> "İşlemci" gibi).
    private string LabelText(string key) =>
        _st.Labels.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : Lang.L(key);

    private string TileText(Metric m)
    {
        string custom = LabelText(m.Label);
        if (custom == m.Label || custom == Lang.L(m.Label)) return Lang.L(m.Tile);
        return m.Tile.StartsWith(m.Label, StringComparison.OrdinalIgnoreCase)
            ? custom + m.Tile[m.Label.Length..]
            : m.Tile;
    }

    /// Bölümler arasına ince çizgi (Ayırıcı çizgiler açıksa).
    private void Sep(float y, float x0, float x1)
    {
        if (_g == null || !_sep) return;
        using var p = new Pen(Color.FromArgb(Math.Min(255, _track.Color.A * 2 + 10), _track.Color), Math.Max(1f, MathF.Round(_k)));
        _g.DrawLine(p, x0, MathF.Round(y) + 0.5f, x1, MathF.Round(y) + 0.5f);
    }

    private static float Ascent(Font f)
    {
        var ff = f.FontFamily;
        return f.Size * ff.GetCellAscent(f.Style) / ff.GetEmHeight(f.Style);
    }

    private float AscentOf(Font f) =>
        f == _label ? _aLabel : f == _name ? _aName : f == _big ? _aBig : f == _small ? _aSmall :
        f == _huge ? _aHuge : f == _giant ? _aGiant : _aUnit;

    private float W(string s, Font f) => s.Length == 0 ? 0 : _mg.MeasureString(s, f, PointF.Empty, _fmt).Width;

    // ================= dışa açık =================

    public Size Measure(Snapshot s)
    {
        var c = Layout(null, s);
        int m = ShadowMargin;
        float th = TitleH;
        int w = Math.Max(c.Width, th > 0 ? (int)MathF.Ceiling(W(_st.OverlayTitle, _titleFont!) + 24 * _k * _pad) : 0);
        return new Size(w + 2 * m, c.Height + (int)MathF.Ceiling(th) + 2 * m);
    }

    /// Kullanıcının verdiği başlık için ayrılan yükseklik (başlık yoksa 0).
    private float TitleH => string.IsNullOrWhiteSpace(_st.OverlayTitle) ? 0 : 26 * _k * (0.8f + 0.2f * _dens);

    private void DrawTitle(float width)
    {
        float th = TitleH;
        if (th <= 0 || _g == null) return;
        float p = 12 * _k * _pad;
        float b = th * 0.72f;
        Str(_st.OverlayTitle, _titleFont!, _fg, p, b - Ascent(_titleFont!));
        using var line = new Pen(Color.FromArgb(Math.Min(255, _track.Color.A * 2), _track.Color), Math.Max(1f, MathF.Round(_k)));
        _g.DrawLine(line, p, th - 0.5f, width - p, th - 0.5f);
    }

    private Bitmap? _bgCache;
    private string _bgKey = "";

    public void Draw(Graphics g, Snapshot s, Size size, bool loose)
    {
        int m = ShadowMargin;
        var rect = new RectangleF(m + 0.5f, m + 0.5f, size.Width - 2 * m - 1f, size.Height - 2 * m - 1f);
        float r = _st.Radius * _k;
        bool own = OwnPanels;
        string cardsKey = "";
        if (own)
        {
            // kartların yeri ölçüm geçişinde not edilir; zeminleri aşağıda bir kez çizilip saklanır
            Layout(null, s);
            cardsKey = CardsKey();
        }

        // gölge ve panel her karede aynı: bir kez çizilip saklanır, sonra tek kopyalamayla basılır
        string key = string.Create(Inv, $"{size.Width}x{size.Height}|{_colorKey}|{_st.PanelStyle}|{_st.Radius}|{m}|{_st.ShadowStrength}|{_st.AccentStrip}|{TitleH:0}|{cardsKey}");
        if (_bgCache == null || key != _bgKey)
        {
            _bgKey = key;
            _bgCache?.Dispose();
            _bgCache = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using var bgG = Graphics.FromImage(_bgCache);
            Prepare(bgG);
            bgG.Clear(Color.Transparent);
            if (own) DrawCards(bgG, m, m + TitleH, m);
            else DrawPanel(bgG, rect, r, m);
        }
        var oldMode = g.CompositingMode;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(_bgCache, new Rectangle(0, 0, _bgCache.Width, _bgCache.Height), 0, 0, _bgCache.Width, _bgCache.Height, GraphicsUnit.Pixel);
        g.CompositingMode = oldMode;

        using (var path = Rounded(rect, r))
        {
            if (_st.AccentStrip && !own)
            {
                var state = g.Save();
                g.SetClip(path);
                g.FillRectangle(HeatMode ? _hotNow : _bar, rect.X, rect.Y, 3 * _k, rect.Height);
                g.Restore(state);
            }
            if (loose) g.DrawPath(_borderLoose, path);
        }
        var st2 = g.Save();
        g.TranslateTransform(m, m);
        if (TitleH > 0)
        {
            _g = g;
            DrawTitle(size.Width - 2 * m);
            g.TranslateTransform(0, TitleH);
        }
        Layout(g, s);
        g.Restore(st2);
    }

    private void DrawPanel(Graphics g, RectangleF rect, float r, int m)
    {
        if (m > 0) DrawShadow(g, rect, r, m);
        using (var path = Rounded(rect, r))
        {
            switch (_st.PanelStyle)
            {
                case 1: // cam: üstten alta hafif ışık geçişi, üst kenarda parlak çizgi
                {
                    int a = _bg.Color.A;
                    if (a > 0)
                    {
                        using var lg = new LinearGradientBrush(RectangleF.Inflate(rect, 0, 1),
                            Color.FromArgb(Math.Min(255, a + 24), Mix(_themeBg, Color.White, 0.16f)), Color.FromArgb(a, _themeBg), 90f);
                        g.FillPath(lg, path);
                    }
                    var state = g.Save();
                    g.SetClip(path);
                    // üst yarıda camdaki gibi hafif bir yansıma
                    var sheen = new RectangleF(rect.X, rect.Y, rect.Width, Math.Max(2f, rect.Height * 0.45f));
                    using (var sb = new LinearGradientBrush(RectangleF.Inflate(sheen, 0, 1),
                               Color.FromArgb(24, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                        g.FillRectangle(sb, sheen);
                    using (var hl = new Pen(Color.FromArgb(84, 255, 255, 255), Math.Max(1f, _k)))
                        g.DrawLine(hl, rect.X + r, rect.Y + 1, rect.Right - r, rect.Y + 1);
                    g.Restore(state);
                    using (var bp = new Pen(Color.FromArgb(58, 255, 255, 255))) g.DrawPath(bp, path);
                    break;
                }
                case 2: // çerçeve: neredeyse saydam zemin, belirgin kenar
                {
                    using (var fb = new SolidBrush(Color.FromArgb(_bg.Color.A * 2 / 5, _themeBg))) g.FillPath(fb, path);
                    using var bp = new Pen(Color.FromArgb(150, ((SolidBrush)_bar).Color), Math.Max(1.5f, 1.5f * _k));
                    g.DrawPath(bp, path);
                    break;
                }
                default:
                    if (_hasBg)
                    {
                        int a = _bg.Color.A;
                        using (var lg = new LinearGradientBrush(RectangleF.Inflate(rect, 0, 1),
                                   Color.FromArgb(a, Mix(_themeBg, Color.White, 0.055f)), Color.FromArgb(a, _themeBg), 90f))
                            g.FillPath(lg, path);
                        var state = g.Save();
                        g.SetClip(path);
                        using (var hl = new Pen(Color.FromArgb((int)(20 * a / 255f), 255, 255, 255), Math.Max(1f, _k)))
                            g.DrawLine(hl, rect.X + r, rect.Y + 1, rect.Right - r, rect.Y + 1);
                        g.Restore(state);
                    }
                    if (_hasBorder) g.DrawPath(_border, path);
                    break;
            }
        }
    }

    /// Yumuşak gölge: üst üste binen, genişleyen ve sönükleşen yuvarlak dikdörtgenler.
    private void DrawShadow(Graphics g, RectangleF r, float rad, int m)
    {
        float strength = (_st.PanelStyle == 2 ? 0.5f : Math.Clamp(_bg.Color.A / 255f + 0.25f, 0.3f, 1f)) * _st.ShadowStrength / 100f;
        const int steps = 9;
        for (int i = steps; i >= 1; i--)
        {
            float grow = i * m / (float)steps;
            var sr = new RectangleF(r.X - grow * 0.8f, r.Y - grow * 0.4f + m * 0.28f, r.Width + grow * 1.6f, r.Height + grow * 1.35f);
            using var p = Rounded(sr, rad + grow);
            using var b = new SolidBrush(Color.FromArgb(Math.Clamp((int)(8 * strength), 0, 255), 0, 0, 0));
            g.FillPath(b, p);
        }
    }

    // ================= yerleşim =================

    private Size Layout(Graphics? g, Snapshot s)
    {
        _g = g;
        if (g == null) _cards.Clear();
        HasHot = false;
        var st = _st;
        if (!s.Ready) return Message(s);
        if (st.Layout == Layouts.Custom) return Custom(s);
        if (!(st.ShowCpu || st.ShowGpu || st.ShowRam || st.ShowDisk || st.ShowNet))
            return Message(s);
        return st.Layout switch
        {
            Layouts.Strip => Horizontal(s, tempsOnly: false),
            Layouts.Compact => Compact(s),
            Layouts.TempsOnly => TempsOnly(s),
            Layouts.Mini => Horizontal(s, tempsOnly: true),
            Layouts.Gauges => Gauges(s),
            Layouts.Graph => Graph(s),
            Layouts.Cards => Cards(s),
            Layouts.VBars => VBars(s),
            Layouts.Fill => FillBars(s),
            Layouts.Badges => Badges(s),
            Layouts.Dock => Dock(s),
            Layouts.Digital => Digital(s),
            Layouts.Poster => Poster(s),
            Layouts.Terminal => Terminal(s),
            Layouts.Dots => Dots(s),
            Layouts.Duo => Duo(s),
            Layouts.Waves => Waves(s),
            _ => Vertical(s),
        };
    }

    private Size Message(Snapshot s, string? custom = null)
    {
        float w = 236 * _k;
        _P = 12 * _k;
        string text = custom ?? (s.Error != null ? "Sensörler açılamadı" :
                      !s.Ready ? "Sensörler okunuyor…" : "Hiçbir bölüm seçili değil");
        Text(Lang.L(text), _name!, s.Error != null ? _hot : _dim, _P, 20 * _k);
        float h = 32 * _k;
        if (s.Error != null)
        {
            Text(Ellipsize(s.Error, _unit!, w - 2 * _P), _unit!, _faint, _P, 37 * _k);
            h = 48 * _k;
        }
        return new Size((int)Math.Ceiling(w), (int)Math.Ceiling(h));
    }

    private float TW(params (string t, Font f)[] parts)
    {
        float w = 0;
        foreach (var p in parts) w += W(p.t, p.f);
        return w;
    }

    private Size Vertical(Snapshot s)
    {
        var st = _st;
        float k = _k, d = _dens;
        Font small = _small!, unit = _unit!, big = _big!, label = _label!, name = _name!;
        bool gpu = st.ShowGpu && s.GpuName.Length > 0;
        bool gpuRow3 = gpu && (st.GpuVram || st.GpuFan);
        bool disks = st.ShowDisk && s.Disks.Length > 0;
        bool net = st.ShowNet && (s.NetDown != null || s.NetUp != null);

        // --- sütun genişlikleri: şablon metinlerden, değerler değişse de panel titremesin ---
        float col1 = 0, col2 = 0, col3 = 0;
        float pct = TW(("%", unit), ("100", small));
        float rate = TW(("R ", unit), ("99.9", small), (" MB/s", unit));
        if (st.ShowCpu)
        {
            col1 = Math.Max(col1, pct);
            if (st.CpuClock) col2 = Math.Max(col2, TW(("8.88", small), (" GHz", unit)));
            if (st.CpuPower) col3 = Math.Max(col3, TW(("888", small), (" W", unit)));
        }
        if (gpu)
        {
            col1 = Math.Max(col1, pct);
            if (st.GpuClock) col2 = Math.Max(col2, TW(("8888", small), (" MHz", unit)));
            if (st.GpuPower) col3 = Math.Max(col3, TW(("888", small), (" W", unit)));
            if (gpuRow3)
            {
                if (st.GpuVram) col1 = Math.Max(col1, TW(("88,8/88", small), (" GB", unit)));
                if (st.GpuFan) col3 = Math.Max(col3, TW(("8888", small), (" RPM", unit)));
            }
        }
        if (disks && st.DiskRates) { col1 = Math.Max(col1, rate); col2 = Math.Max(col2, rate); }
        if (net) { col1 = Math.Max(col1, rate); col2 = Math.Max(col2, rate); }

        float gap = 14 * k;
        float labelCol = MaxLabelW("FPS", "CPU", "GPU", "RAM", "DISK", "NET") + 12 * k;
        _P = 12 * k * (0.85f + 0.15f * d) * _pad;
        _C = _P + labelCol;
        _C2 = _C + col1 + gap;
        float right = col2 > 0 ? _C2 + col2 : _C + col1;
        if (col3 > 0) right += gap + col3;

        // başlık satırı da sığmalı: büyük değer + (isimler açıksa) makul bir isim alanı
        float bigW = TW(("100", big), ("°C", unit));
        float headerNeed = bigW + (st.ShowNames ? 110 * k : 0);
        if (st.ShowRam) headerNeed = Math.Max(headerNeed, bigW + 10 * k + W("88.8 / 88.8 GB", name));
        right = Math.Max(right, _C + headerNeed);
        _R = right;
        float width = _R + _P;

        _y = 10 * k * d * _pad;
        bool first = true;
        void Gap()
        {
            if (!first) { Sep(_y + 6 * k * d, _P, _R); _y += 12 * k * d; }
            first = false;
        }

        if (st.ShowFps && s.Fps is float fps)
        {
            Gap();
            Header("FPS", s.FrameMs is float ms ? ms.ToString("0.0", Inv) + " ms" : "", fps.ToString("0", Inv), "", FpsBrush(fps));
        }

        // çubuklar açıksa yük, çubuğun sağında yazar; altta sadece açık olan ek değerler kalır
        bool loadBars = st.BarStyle != 0;
        if (st.ShowCpu)
        {
            Gap();
            var (tv, tb) = Temp(s.CpuTemp, st.CpuWarn, st.CpuHot);
            Header("CPU", st.ShowNames ? s.CpuName : "", tv, TempUnit, tb);
            if (loadBars) LoadBar(s.CpuLoad);
            if (!loadBars || st.CpuClock || st.CpuPower)
            {
                float b = RowBase();
                float x = _C;
                if (!loadBars) { Run(_C, b, Align.Left, PctParts(s.CpuLoad, small, _fg)); x = _C2; }
                if (st.CpuClock)
                    Run(x, b, Align.Left, (s.CpuClock is float c ? (c / 1000f).ToString("0.00", Inv) : "–", small, _fg),
                        (" GHz", unit, _dim));
                if (st.CpuPower)
                    Run(_R, b, Align.Right, (Watts(s.CpuPower), small, _fg), (" W", unit, _dim));
                NextRow();
            }
        }

        if (gpu)
        {
            Gap();
            var (tv, tb) = Temp(s.GpuTemp, st.GpuWarn, st.GpuHot);
            Header("GPU", st.ShowNames ? s.GpuName : "", tv, TempUnit, tb);
            if (loadBars) LoadBar(s.GpuLoad);
            float b;
            if (!loadBars || st.GpuClock || st.GpuPower)
            {
                b = RowBase();
                float x = _C;
                if (!loadBars) { Run(_C, b, Align.Left, PctParts(s.GpuLoad, small, _fg)); x = _C2; }
                if (st.GpuClock) Run(x, b, Align.Left, (Num(s.GpuClock), small, _fg), (" MHz", unit, _dim));
                if (st.GpuPower) Run(_R, b, Align.Right, (Watts(s.GpuPower), small, _fg), (" W", unit, _dim));
                NextRow();
            }

            if (gpuRow3)
            {
                b = RowBase();
                if (st.GpuVram)
                {
                    string vram = s.VramUsed is float vu
                        ? (s.VramTotal is float vt && vt > 0
                            ? $"{(vu / 1024f).ToString("0.0", Inv)}/{(vt / 1024f).ToString("0.#", Inv)}"
                            : (vu / 1024f).ToString("0.0", Inv))
                        : "–";
                    Run(_C, b, Align.Left, (vram, small, _fg), (" GB", unit, _dim));
                }
                if (st.GpuFan) Run(_R, b, Align.Right, (Num(s.GpuFan), small, _fg), (" RPM", unit, _dim));
                NextRow();
            }
        }

        if (st.ShowRam)
        {
            Gap();
            string used = s.RamUsed is float u && s.RamTotal is float t
                ? $"{u.ToString("0.0", Inv)} / {t.ToString("0.0", Inv)} GB"
                : "";
            Header("RAM", used, Pct(s.RamLoad), "", _fg);
            Bar(s.RamLoad);
        }

        if (disks)
        {
            foreach (var dk in s.Disks)
            {
                Gap();
                var (tv, tb) = Temp(dk.Temp, st.DiskWarn, st.DiskHot);
                string nm = !st.ShowNames ? "" :
                    dk.Used is float du ? $"{dk.Name}  %{du.ToString("0", Inv)}" : dk.Name;
                Header("DISK", nm, tv, TempUnit, tb);
                if (st.DiskRates)
                {
                    float b = RowBase();
                    var (rv, ru) = Rate(dk.Read);
                    var (wv, wu) = Rate(dk.Write);
                    Run(_C, b, Align.Left, ("R ", unit, _dim), (rv, small, _fg), (ru, unit, _dim));
                    Run(_C2, b, Align.Left, ("W ", unit, _dim), (wv, small, _fg), (wu, unit, _dim));
                    NextRow();
                }
                if (st.BarStyle != 0) LoadBar(dk.Activity);
            }
        }

        if (net)
        {
            Gap();
            float b = _y + 14 * k * (0.5f + 0.5f * d);
            Lbl("NET", _P, b);
            var (dv, du) = Rate(s.NetDown);
            var (uv, uu) = Rate(s.NetUp);
            Run(_C, b, Align.Left, ("↓ ", unit, _dim), (dv, small, _fg), (du, unit, _dim));
            Run(_C2, b, Align.Left, ("↑ ", unit, _dim), (uv, small, _fg), (uu, unit, _dim));
            _y = b + 4 * k * d;
        }

        _y += 11 * k * d * _pad;
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(_y));
    }

    private Size Horizontal(Snapshot s, bool tempsOnly)
    {
        var st = _st;
        float k = _k, d = _dens;
        float h = 30 * k * (0.8f + 0.2f * d) * (0.7f + 0.3f * _pad);
        float b = h / 2 + 4.5f * k;
        _x = 12 * k * (0.85f + 0.15f * d) * _pad;
        float pad = _x;
        bool first = true;

        void Item(string label)
        {
            if (!first) _x += 14 * k * d;
            first = false;
            _x += Lbl(label, _x, b) + 7 * k;
        }

        void Slot(float slot, string v, string unit, Brush brush)
        {
            Run(_x + slot, b, Align.Right, (v, _small!, brush), (unit, _unit!, _dim));
            _x += slot + 6 * k;
        }

        if (!tempsOnly && st.ShowFps && s.Fps is float fps)
        {
            Item("FPS");
            Slot(_slotFps, fps.ToString("0", Inv), "", FpsBrush(fps));
        }
        if (st.ShowCpu)
        {
            Item("CPU");
            var (tv, tb) = Temp(s.CpuTemp, st.CpuWarn, st.CpuHot);
            Slot(_slotTemp, tv, "°", tb);
            if (!tempsOnly) Slot(_slotPct, Pct(s.CpuLoad), "", _fg);
        }
        if (st.ShowGpu && s.GpuName.Length > 0)
        {
            Item("GPU");
            var (tv, tb) = Temp(s.GpuTemp, st.GpuWarn, st.GpuHot);
            Slot(_slotTemp, tv, "°", tb);
            if (!tempsOnly) Slot(_slotPct, Pct(s.GpuLoad), "", _fg);
        }
        if (st.ShowRam && !tempsOnly)
        {
            Item("RAM");
            Slot(_slotPct, Pct(s.RamLoad), "", _fg);
        }
        if (st.ShowDisk && s.Disks.Length > 0)
        {
            Item("DISK");
            foreach (var dk in s.Disks)
            {
                var (tv, tb) = Temp(dk.Temp, st.DiskWarn, st.DiskHot);
                Slot(_slotTemp, tv, "°", tb);
            }
        }
        if (st.ShowNet && !tempsOnly && (s.NetDown != null || s.NetUp != null))
        {
            Item("↓");
            var (dv, du) = Rate(s.NetDown);
            Slot(_slotRate, dv, du, _fg);
            _x += 2 * k;
            _x += Lbl("↑", _x, b) + 7 * k;
            var (uv, uu) = Rate(s.NetUp);
            Slot(_slotRate, uv, uu, _fg);
        }

        if (first) return Message(new Snapshot { Ready = true }, "Bu düzende gösterilecek veri yok");
        _x += pad - 6 * k;
        return new Size((int)Math.Ceiling(_x), (int)Math.Ceiling(h));
    }

    // ---------- Kompakt: bileşen başına tek satır ----------

    private Size Compact(Snapshot s)
    {
        var st = _st;
        float k = _k, d = _dens;
        Font label = _label!, small = _small!, unit = _unit!;
        bool gpu = st.ShowGpu && s.GpuName.Length > 0;
        bool net = st.ShowNet && (s.NetDown != null || s.NetUp != null);

        _P = 12 * k * (0.85f + 0.15f * d) * _pad;
        float labelCol = MaxLabelW("FPS", "CPU", "GPU", "RAM", "DISK", "NET") + 12 * k;
        float gap = 10 * k;
        float xT = _P + labelCol;
        float xL = xT + _slotTemp + gap;
        float right = xL + _slotPct;
        float rateW = W("↓ ", unit) + W("99.9", small) + W("M", unit);
        if (net) right = Math.Max(right, xT + rateW * 2 + gap);
        float width = right + _P;

        float rowH = 21 * k * (0.75f + 0.25f * d);
        _y = 7 * k * d * _pad;
        int rows = 0;
        float Base() => _y + rowH * 0.72f;

        void Line(string lbl, (string v, Brush b)? temp, float? pct)
        {
            if (rows > 0) Sep(_y, _P, right);
            float b = Base();
            Lbl(lbl, _P, b);
            if (temp is var (tv, tb))
                Run(xT + _slotTemp, b, Align.Right, (tv, small, tb), ("°", unit, _dim));
            if (pct != null)
                Run(right, b, Align.Right, PctParts(pct, small, _fg));
            _y += rowH;
            rows++;
        }

        if (st.ShowFps && s.Fps is float fps)
        {
            float b = Base();
            Lbl("FPS", _P, b);
            if (s.FrameMs is float ms) Run(xT + _slotTemp, b, Align.Right, (ms.ToString("0.0", Inv), small, _dim), (" ms", unit, _dim));
            Run(right, b, Align.Right, (fps.ToString("0", Inv), small, FpsBrush(fps)));
            _y += rowH;
            rows++;
        }
        if (st.ShowCpu) Line("CPU", Temp(s.CpuTemp, st.CpuWarn, st.CpuHot), s.CpuLoad);
        if (gpu) Line("GPU", Temp(s.GpuTemp, st.GpuWarn, st.GpuHot), s.GpuLoad);
        if (st.ShowRam) Line("RAM", null, s.RamLoad);
        if (st.ShowDisk)
            foreach (var dk in s.Disks)
                Line("DISK", Temp(dk.Temp, st.DiskWarn, st.DiskHot), dk.Activity);
        if (net)
        {
            float b = Base();
            Lbl("NET", _P, b);
            var (dv, du) = RateShort(s.NetDown);
            var (uv, uu) = RateShort(s.NetUp);
            Run(xT, b, Align.Left, ("↓ ", unit, _dim), (dv, small, _fg), (du, unit, _dim));
            Run(right, b, Align.Right, ("↑ ", unit, _dim), (uv, small, _fg), (uu, unit, _dim));
            _y += rowH;
            rows++;
        }

        if (rows == 0) return Message(new Snapshot { Ready = true }, "Bu düzende gösterilecek veri yok");
        _y += 7 * k * d * _pad;
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(_y));
    }

    // ---------- Sadece sıcaklık: büyük dereceler ----------

    private Size TempsOnly(Snapshot s)
    {
        var st = _st;
        float k = _k, d = _dens;
        Font label = _label!, huge = _huge!, unit = _unit!;
        var items = new List<(string label, float? temp, int warn, int hot)>(6);
        if (st.ShowCpu) items.Add(("CPU", s.CpuTemp, st.CpuWarn, st.CpuHot));
        if (st.ShowGpu && s.GpuName.Length > 0) items.Add(("GPU", s.GpuTemp, st.GpuWarn, st.GpuHot));
        if (st.ShowDisk) foreach (var dk in s.Disks) items.Add(("DISK", dk.Temp, st.DiskWarn, st.DiskHot));
        if (items.Count == 0) return Message(new Snapshot { Ready = true }, "Sıcaklık gösteren bölüm seçili değil");

        _P = 14 * k * (0.85f + 0.15f * d) * _pad;
        float labelCol = MaxLabelW("CPU", "GPU", "DISK") + 18 * k;
        float valueW = W("100", huge) + W("°C", unit);
        float width = _P + labelCol + valueW + _P;
        float rowH = 34 * k * (0.75f + 0.25f * d);
        _y = 6 * k * d * _pad;
        foreach (var (lbl, temp, warn, hot) in items)
        {
            float b = _y + rowH * 0.78f;
            Lbl(lbl, _P, b);
            var (tv, tb) = Temp(temp, warn, hot);
            Run(width - _P, b, Align.Right, (tv, huge, tb), (TempUnit, unit, _dim));
            _y += rowH;
        }
        _y += 8 * k * d * _pad;
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(_y));
    }

    // ---------- Göstergeler: halka göstergeler ----------

    private Size Gauges(Snapshot s)
    {
        var st = _st;
        float k = _k, d = _dens;
        var items = new List<(string label, float? arc, string value, string unit, Brush brush, string sub)>(6);

        if (st.ShowCpu)
        {
            var (tv, tb) = Temp(s.CpuTemp, st.CpuWarn, st.CpuHot);
            items.Add(("CPU", s.CpuLoad, tv, "°", tb, Pct(s.CpuLoad)));
        }
        if (st.ShowGpu && s.GpuName.Length > 0)
        {
            var (tv, tb) = Temp(s.GpuTemp, st.GpuWarn, st.GpuHot);
            items.Add(("GPU", s.GpuLoad, tv, "°", tb, Pct(s.GpuLoad)));
            if (st.GpuVram && s.VramUsed is float vu && s.VramTotal is float vt && vt > 0)
                items.Add(("VRAM", vu / vt * 100f, (vu / 1024f).ToString("0.0", Inv), " GB", _fg,
                    Pct(vu / vt * 100f)));
        }
        if (st.ShowRam)
            items.Add(("RAM", s.RamLoad, Pct(s.RamLoad), "", _fg,
                s.RamUsed is float u ? u.ToString("0.0", Inv) + " GB" : ""));
        if (st.ShowDisk && s.Disks.Length > 0)
        {
            var dk = s.Disks[0];
            var (tv, tb) = Temp(dk.Temp, st.DiskWarn, st.DiskHot);
            items.Add(("DISK", dk.Activity, tv, "°", tb, Pct(dk.Activity)));
        }
        if (items.Count == 0) return Message(new Snapshot { Ready = true }, "Bu düzende gösterilecek veri yok");

        float D = 62 * k;
        float gap = 12 * k * d;
        float pad = 12 * k * (0.85f + 0.15f * d) * _pad;
        float width = pad * 2 + items.Count * D + (items.Count - 1) * gap;
        float top = 10 * k * d * _pad;
        float height = top + D + 26 * k + 8 * k * d * _pad;
        float sw = st.BarStyle switch { 0 => 2.5f * k, 2 => 7f * k, _ => 5f * k };

        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i];
            float cx = pad + D / 2 + i * (D + gap);
            float cy = top + D / 2;
            if (_g != null)
            {
                var rect = new RectangleF(cx - D / 2 + sw / 2, cy - D / 2 + sw / 2, D - sw, D - sw);
                using var tp = new Pen(_track.Color, sw) ;
                _g.DrawArc(tp, rect, 135, 270);
                if (it.arc is float a && a > 0.5f)
                {
                    using var vp = new Pen(((SolidBrush)BarFor(Math.Clamp(a, 0, 100) / 100f)).Color, sw) ;
                    _g.DrawArc(vp, rect, 135, 270 * Math.Clamp(a, 0, 100) / 100f);
                }
            }
            Run(cx, cy + _aBig * 0.36f, Align.Center, (it.value, _big!, it.brush), (it.unit, _unit!, _dim));
            Run(cx, cy + D / 2 - 1 * k, Align.Center, (it.sub, _unit!, _dim));
            Lbl(it.label, cx, top + D + 16 * k, Align.Center);
        }
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(height));
    }

    // ---------- Grafik: sıcaklık eğrileri ----------

    private Size Graph(Snapshot s)
    {
        var st = _st;
        float k = _k, d = _dens;
        bool gpu = st.ShowGpu && s.GpuName.Length > 0;
        if (!st.ShowCpu && !gpu && !st.ShowRam)
            return Message(new Snapshot { Ready = true }, "Grafik için İşlemci, Ekran kartı ya da Bellek seç");

        float width = 244 * k;
        _P = 12 * k * (0.85f + 0.15f * d) * _pad;
        _C = _P + MaxLabelW("CPU", "GPU", "RAM", "DISK") + 12 * k;
        _R = width - _P;
        _y = 10 * k * d * _pad;
        bool first = true;
        void Gap()
        {
            if (!first) { Sep(_y + 6 * k * d, _P, _R); _y += 12 * k * d; }
            first = false;
        }
        var h = History;

        if (st.ShowCpu)
        {
            Gap();
            var (tv, tb) = Temp(s.CpuTemp, st.CpuWarn, st.CpuHot);
            Header("CPU", st.ShowNames ? s.CpuName : "", tv, TempUnit, tb);
            Spark(h, h?.CpuTemp, percent: false);
        }
        if (gpu)
        {
            Gap();
            var (tv, tb) = Temp(s.GpuTemp, st.GpuWarn, st.GpuHot);
            Header("GPU", st.ShowNames ? s.GpuName : "", tv, TempUnit, tb);
            Spark(h, h?.GpuTemp, percent: false);
        }
        if (st.ShowRam)
        {
            Gap();
            string used = s.RamUsed is float u && s.RamTotal is float t
                ? $"{u.ToString("0.0", Inv)} / {t.ToString("0.0", Inv)} GB" : "";
            Header("RAM", used, Pct(s.RamLoad), "", _fg);
            Spark(h, h?.RamLoad, percent: true);
        }
        _y += 11 * k * d * _pad;
        return new Size((int)Math.Ceiling(width), (int)Math.Ceiling(_y));
    }

    private void Spark(History? h, float[]? series, bool percent)
    {
        float k = _k;
        _y += 2 * k * _dens;
        float gh = 34 * k * (0.75f + 0.25f * _dens);
        var area = new RectangleF(_C, _y, _R - _C, gh);
        _y += gh;
        if (_g == null) return;

        using (var tp = new Pen(_track.Color, Math.Max(1f, k)))
            _g.DrawLine(tp, area.Left, area.Bottom, area.Right, area.Bottom);
        if (h == null || series == null || h.Count < 2) return;

        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = Math.Max(0, h.Count - _st.GraphLen); i < h.Count; i++)
        {
            float v = h.At(series, i);
            if (float.IsNaN(v)) continue;
            lo = Math.Min(lo, v);
            hi = Math.Max(hi, v);
        }
        if (lo > hi) return;
        if (percent) { lo = 0; hi = 100; }
        else
        {
            lo -= 3; hi += 3;
            if (hi - lo < 16) { float mid = (hi + lo) / 2; lo = mid - 8; hi = mid + 8; }
        }

        int len = Math.Clamp(_st.GraphLen, 2, History.Len);
        int n = Math.Min(h.Count, len), first = h.Count - n;
        var pts = new List<PointF>(n);
        float step = area.Width / (len - 1);
        float x0 = area.Right - (n - 1) * step;
        for (int i = first; i < h.Count; i++)
        {
            float v = h.At(series, i);
            if (float.IsNaN(v)) continue;
            float y = area.Bottom - (v - lo) / (hi - lo) * (area.Height - 2 * k) - k;
            pts.Add(new PointF(x0 + (i - first) * step, y));
        }
        if (pts.Count < 2) return;

        var arr = pts.ToArray();
        using (var fillPath = new GraphicsPath())
        {
            fillPath.AddLines(arr);
            fillPath.AddLine(arr[^1], new PointF(arr[^1].X, area.Bottom));
            fillPath.AddLine(new PointF(arr[^1].X, area.Bottom), new PointF(arr[0].X, area.Bottom));
            fillPath.CloseFigure();
            using var fb = new SolidBrush(Color.FromArgb(Math.Min(60, _bar.Color.A / 4), _bar.Color));
            _g.FillPath(fb, fillPath);
        }
        float lw = _st.BarStyle == 2 ? 2.2f * k : 1.5f * k;
        using (var lp = new Pen(_bar.Color, lw) { LineJoin = LineJoin.Round })
            _g.DrawLines(lp, arr);
        var last = arr[^1];
        float r = 2.2f * k;
        _g.FillEllipse(_bar, last.X - r, last.Y - r, r * 2, r * 2);
    }

    private static (string, string) RateShort(float? bytesPerSec)
    {
        if (bytesPerSec is not float b) return ("–", "");
        float kb = b / 1024f;
        if (kb < 1000) return (kb < 10 ? kb.ToString("0.0", Inv) : kb.ToString("0", Inv), "K");
        float mb = kb / 1024f;
        if (mb < 1000) return (mb < 100 ? mb.ToString("0.0", Inv) : mb.ToString("0", Inv), "M");
        return ((mb / 1024f).ToString("0.0", Inv), "G");
    }

    // ---------- etiketler: metin ya da Lucide ikonu ----------

    private static readonly Dictionary<string, string> LabelIcons = new()
    {
        ["CPU"] = "cpu", ["GPU"] = "gpu", ["RAM"] = "memory-stick", ["DISK"] = "hard-drive",
        ["NET"] = "network", ["VRAM"] = "layers", ["↓"] = "arrow-down", ["↑"] = "arrow-up",
        ["FAN"] = "fan", ["SAAT"] = "timer", ["FPS"] = "gauge",
    };

    private bool IconLabels => _st.LabelStyle == 1;
    private float IconPx => 14f * _k;

    private float LabelW(string s) =>
        IconLabels && LabelIcons.ContainsKey(s) ? IconPx : TrackedW(LabelText(s));

    private float Tracking => 0.85f * _k * _st.LabelSize / 100f;

    private float TrackedW(string s)
    {
        if (s.Length == 0) return 0;
        float w = 0;
        foreach (char c in s) w += W(c.ToString(), _label!);
        return w + Tracking * (s.Length - 1);
    }

    /// Bölüm etiketini çizer (metin ya da ikon), genişliğini döndürür.
    private float Lbl(string s, float x, float baseline, Align a = Align.Left, Brush? color = null)
    {
        if (!(IconLabels && LabelIcons.TryGetValue(s, out var icon)))
        {
            string text = LabelText(s);
            float tw = TrackedW(text);
            float tx = a == Align.Right ? x - tw : a == Align.Center ? x - tw / 2 : x;
            var brush = color ?? LabelBrush(s);
            foreach (char c in text)
            {
                string cs = c.ToString();
                Str(cs, _label!, brush, tx, baseline - _aLabel);
                tx += W(cs, _label!) + Tracking;
            }
            return tw;
        }
        float w = IconPx;
        float left = a == Align.Right ? x - w : a == Align.Center ? x - w / 2 : x;
        float cy = baseline - 3.7f * _k;
        if (_g != null)
        {
            var r = new RectangleF(left, cy - w / 2, w, w);
            if (_fx == 1)
                ShowMyTemps.UI.Icons.Draw(_g, icon, new RectangleF(r.X + _shadowOff, r.Y + _shadowOff, w, w), _shade.Color, 2.1f);
            else if (_fx == 2)
                ShowMyTemps.UI.Icons.Draw(_g, icon, r, _outline.Color, 4.4f);
            ShowMyTemps.UI.Icons.Draw(_g, icon, r, ((SolidBrush)(color ?? LabelBrush(s))).Color, 2.1f);
        }
        return w;
    }

    // ================= parçalar =================

    private string TempUnit => _st.TempSymbol == 1 ? "°" : _st.Fahrenheit ? "°F" : "°C";

    private void Header(string label, string name, string big, string bigUnit, Brush bigBrush)
    {
        float k = _k, d = _dens;
        float b = _y + 15.5f * k * (0.5f + 0.5f * d);
        Lbl(label, _P, b);
        float bw = Run(_R, b, Align.Right, (big, _big!, bigBrush), (bigUnit, _unit!, _dim));
        if (name.Length > 0)
            Text(Ellipsize(name, _name!, _R - bw - 10 * k - _C), _name!, _dim, _C, b);
        _y = b + 6.5f * k * d;
    }

    private float RowBase() => _y + 13 * _k * (0.5f + 0.5f * _dens);

    /// Yük çubuğu ve yüzdesi aynı satırda: çubuk solda, yüzde sağda (değer ile çubuk göz göze).
    private void LoadBar(float? pct)
    {
        float k = _k;
        float rowH = 15 * k * (0.75f + 0.25f * _dens);
        _y += 3 * k * _dens;
        float h = BarThickness;
        float pw = TW(("100", _small!), ("%", _unit!));
        float frac = pct is float p ? Math.Clamp(p, 0, 100) / 100f : 0;
        float cy = _y + rowH / 2;
        DrawBar(_C, cy - h / 2, _R - pw - 10 * k - _C, h, frac, BarFor(frac));
        Run(_R, cy + _small!.Size * 0.36f, Align.Right, PctParts(pct, _small!, _fg));
        _y += rowH;
    }
    private void NextRow() => _y = RowBase() + 5 * _k * _dens;

    private void Bar(float? pct)
    {
        if (_st.BarStyle == 0) return;
        _y += 4 * _k * _dens;
        float h = BarThickness;
        float frac = pct is float p ? Math.Clamp(p, 0, 100) / 100f : 0;
        // yük çubuklarıyla aynı yerde biter: tüm çubukların sağ ucu hizalı, sağdaki sütun yüzdelere ayrılmış
        float right = _R - TW(("100", _small!), ("%", _unit!)) - 10 * _k;
        DrawBar(_C, _y, right - _C, h, frac, BarFor(frac));
        _y += h;
    }

    private float BarThickness => _st.BarStyle == 2 ? Math.Max(4f, 5f * _k) : Math.Max(2.5f, 3f * _k);

    /// Bölmeli çubuk: eşit aralıklı küçük dilimler (gösterge ışıkları gibi).
    private void SegmentBar(float x, float y, float w, float h, float frac, Brush brush)
    {
        float seg = Math.Max(3f, 4f * _k), gap = Math.Max(1f, 1.6f * _k);
        int n = Math.Max(1, (int)((w + gap) / (seg + gap)));
        seg = (w - gap * (n - 1)) / n;
        int lit = (int)MathF.Round(n * Math.Clamp(frac, 0, 1));
        for (int i = 0; i < n; i++)
            _g!.FillRectangle(i < lit ? brush : _track, x + i * (seg + gap), y, seg, h);
    }

    /// Kapsül çubuk: yuvarlak uçlu iz, dolu kısım koyudan asıl renge geçer.
    private void DrawBar(float x, float y, float w, float h, float frac, Brush brush)
    {
        if (_g == null || w <= 0) return;
        if (_st.BarShape == 2) { SegmentBar(x, y, w, h, frac, brush); return; }
        if (_st.BarShape == 1)
        {
            _g.FillRectangle(_track, x, y, w, h);
            float fw = w * Math.Clamp(frac, 0, 1);
            if (fw > 0) _g.FillRectangle(brush, x, y, fw, h);
            return;
        }
        float rad = h / 2;
        using (var t = Rounded(new RectangleF(x, y, w, h), rad)) _g.FillPath(_track, t);
        float f = w * Math.Clamp(frac, 0, 1);
        if (f < 0.5f) return;
        f = Math.Max(f, h);
        var c = brush is SolidBrush sb ? sb.Color : _bar.Color;
        using var fp = Rounded(new RectangleF(x, y, f, h), rad);
        using var lg = new LinearGradientBrush(new RectangleF(x - 0.5f, y, f + 1, h),
            Color.FromArgb(c.A, Mix(c, Color.Black, 0.3f)), c, 0f);
        _g.FillPath(lg, fp);
    }

    private void Str(string s, Font f, Brush b, float x, float y)
    {
        if (_g == null || s.Length == 0) return;
        if (_fx == 2 && b is SolidBrush sb)
        {
            // kontur: yazının çevresinde ince koyu bir çizgi (parlak oyun sahnelerinde okunur).
            // Konturu çizmek pahalı; her yazı bir kez küçük bir resme çizilip saklanır.
            var key = (s, f, sb.Color.ToArgb());
            if (!_outlined.TryGetValue(key, out var e))
            {
                if (_outlined.Count > 600) ClearOutlined();
                e = RenderOutlined(s, f, sb.Color);
                _outlined[key] = e;
            }
            int px = (int)MathF.Round(x) - e.pad, py = (int)MathF.Round(y) - e.pad;
            _g.DrawImage(e.bmp, new Rectangle(px, py, e.bmp.Width, e.bmp.Height), 0, 0, e.bmp.Width, e.bmp.Height, GraphicsUnit.Pixel);
            return;
        }
        if (_fx == 1) _g.DrawString(s, f, _shade, x + _shadowOff, y + _shadowOff, _fmt);
        _g.DrawString(s, f, b, x, y, _fmt);
    }

    private (Bitmap, int) RenderOutlined(string s, Font f, Color c)
    {
        // kontur kalınlığı yazı boyutuyla orantılı: küçük yazıda ince kalır, harfler (C/G gibi) kapanmaz
        using var pen = new Pen(_outline.Color, Math.Clamp(f.Size * 0.13f, 1.15f, 3.4f)) { LineJoin = LineJoin.Round };
        int pad = (int)MathF.Ceiling(pen.Width) + 1;
        int w = (int)MathF.Ceiling(W(s, f)) + pad * 2 + 1;
        int h = (int)MathF.Ceiling(f.GetHeight(96f)) + pad * 2 + 1;
        var bmp = new Bitmap(Math.Max(1, w), Math.Max(1, h), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        Prepare(g);
        using (var p = new GraphicsPath())
        {
            p.AddString(s, f.FontFamily, (int)f.Style, f.Size, new PointF(pad, pad), _fmt);
            g.DrawPath(pen, p);
        }
        using var b = new SolidBrush(c);
        g.DrawString(s, f, b, pad, pad, _fmt);
        return (bmp, pad);
    }

    private void ClearOutlined()
    {
        foreach (var e in _outlined.Values) e.bmp.Dispose();
        _outlined.Clear();
    }

    /// Kullanılan bölüm etiketlerinin en genişi (yeniden adlandırılınca sütun da genişlesin).
    private float MaxLabelW(params string[] keys)
    {
        float w = 0;
        foreach (var key in keys) w = Math.Max(w, LabelW(key));
        return w;
    }

    private float Text(string s, Font f, Brush brush, float x, float baseline)
    {
        float w = W(s, f);
        Str(s, f, brush, x, baseline - AscentOf(f));
        return w;
    }

    private float Run(float x, float baseline, Align a, params (string t, Font f, Brush b)[] parts)
    {
        float total = 0;
        Span<float> widths = stackalloc float[parts.Length];
        for (int i = 0; i < parts.Length; i++) { widths[i] = W(parts[i].t, parts[i].f); total += widths[i]; }
        if (_g == null) return total;
        float cx = a == Align.Right ? x - total : a == Align.Center ? x - total / 2 : x;
        for (int i = 0; i < parts.Length; i++)
        {
            var p = parts[i];
            Str(p.t, p.f, p.b, cx, baseline - AscentOf(p.f));
            cx += widths[i];
        }
        return total;
    }

    private string Ellipsize(string s, Font f, float max)
    {
        if (max <= 0) return "";
        if (W(s, f) <= max) return s;
        for (int n = s.Length - 1; n > 0; n--)
        {
            string t = s[..n].TrimEnd() + "…";
            if (W(t, f) <= max) return t;
        }
        return "";
    }

    private (string v, Brush b) Temp(float? celsius, int warn, int hot)
    {
        if (celsius is not float c) return ("–", _faint);
        float shown = _st.Fahrenheit ? c * 9f / 5f + 32f : c;
        if (c >= hot) HasHot = true;
        Brush b = c >= hot ? _hotNow : c >= warn ? _warm : _valueHeat ? HeatBrush(TempHeat(c, warn, hot)) : _fg;
        return (shown.ToString("0", Inv), b);
    }

    private static string Num(float? v) => v is float x ? x.ToString("0", Inv) : "–";

    private static string Pct(float? v) =>
        v is not float x ? "–" : s_pctAfter ? x.ToString("0", Inv) + "%" : "%" + x.ToString("0", Inv);

    /// Yüzde değeri parçaları: "%" küçük yazıyla önde (Türkçe) ya da arkada.
    private (string, Font, Brush)[] PctParts(float? v, Font f, Brush b) => s_pctAfter
        ? [(Num(v), f, b), (v is null ? "" : "%", _unit!, _dim)]
        : [("%", _unit!, _dim), (Num(v), f, b)];

    private static string Watts(float? v) =>
        v is float x ? (x < 10 ? x.ToString("0.0", Inv) : x.ToString("0", Inv)) : "–";

    private static (string, string) Rate(float? bytesPerSec)
    {
        if (bytesPerSec is not float b) return ("–", "");
        float kb = b / 1024f;
        if (kb < 1000) return (kb < 10 ? kb.ToString("0.0", Inv) : kb.ToString("0", Inv), " KB/s");
        float mb = kb / 1024f;
        if (mb < 1000) return (mb < 100 ? mb.ToString("0.0", Inv) : mb.ToString("0", Inv), " MB/s");
        return ((mb / 1024f).ToString("0.00", Inv), " GB/s");
    }

    public static GraphicsPath Rounded(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        if (r.Width <= 0 || r.Height <= 0) return p;
        rad = Math.Min(rad, Math.Min(r.Width, r.Height) / 2);
        if (rad < 0.5f)
        {
            p.AddRectangle(r);
            return p;
        }
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private void DisposeFonts()
    {
        _label?.Dispose(); _name?.Dispose(); _big?.Dispose(); _small?.Dispose(); _unit?.Dispose(); _huge?.Dispose(); _titleFont?.Dispose(); _giant?.Dispose();
    }

    public void Dispose()
    {
        DisposeFonts();
        _fg.Dispose(); _dim.Dispose(); _faint.Dispose(); _warm.Dispose(); _hot.Dispose(); _shade.Dispose();
        _bar.Dispose(); _track.Dispose(); _bg.Dispose(); _border.Dispose(); _borderLoose.Dispose();
        _fmt.Dispose(); _mg.Dispose(); _mBmp.Dispose();
        _hotNow.Dispose(); _heat.Dispose(); _lblCustom.Dispose(); _outline.Dispose(); _bgCache?.Dispose();
        ClearOutlined();
        _gCpu.Dispose(); _gGpu.Dispose(); _gRam.Dispose(); _gDisk.Dispose(); _gNet.Dispose(); _gFps.Dispose();
        foreach (var hb in _heatCache) hb?.Dispose();
    }
}

/// Yüklü yazı tiplerini bulur; kalın varyant yoksa (Semibold ailesi ya da Bold stili) zarifçe geri düşer.
internal static class Fonts
{
    private static HashSet<string>? _installed;

    public static readonly string[] Candidates =
    [
        "Google Sans", "Segoe UI", "Bahnschrift", "Consolas", "Cascadia Mono", "Cascadia Code", "JetBrains Mono",
        "Inter", "Roboto", "Calibri", "Verdana", "Tahoma", "Lucida Console", "Arial",
    ];

    public static bool Exists(string family)
    {
        if (EmbeddedFonts.Find(family) != null) return true;
        if (_installed == null)
        {
            using var col = new InstalledFontCollection();
            _installed = new HashSet<string>(col.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        }
        return _installed.Contains(family);
    }

    public static IEnumerable<string> Available() => Candidates.Where(Exists);

    /// Aile adından Font üretir; gömülü (Google Sans) aileleri de bulur.
    public static Font Create(string family, float size, FontStyle style, GraphicsUnit unit)
    {
        var emb = EmbeddedFonts.Find(family);
        return emb != null ? new Font(emb, size, style, unit) : new Font(family, size, style, unit);
    }

    public static Font Make(string family, bool bold, float px)
    {
        px = Math.Max(1f, px);
        if (!Exists(family)) family = Exists("Google Sans") ? "Google Sans" : "Segoe UI";
        if (bold)
        {
            foreach (var semi in new[] { family + " SemiBold", family + " Semibold" })
                if (Exists(semi)) return Create(semi, px, FontStyle.Regular, GraphicsUnit.Pixel);
            var emb = EmbeddedFonts.Find(family);
            using var ff = emb == null ? new FontFamily(family) : null;
            var fam = emb ?? ff!;
            if (fam.IsStyleAvailable(FontStyle.Bold)) return Create(family, px, FontStyle.Bold, GraphicsUnit.Pixel);
        }
        return Create(family, px, FontStyle.Regular, GraphicsUnit.Pixel);
    }
}

internal static class SampleData
{
    public static readonly History History = MakeHistory();

    private static History MakeHistory()
    {
        var h = new History();
        var rnd = new Random(7);
        float N() => (float)rnd.NextDouble();
        for (int i = 0; i < History.Len; i++)
        {
            float t = i / (float)History.Len;
            float fps = 138 + 10 * MathF.Sin(t * 9f) + N() * 6;
            h.Push(new Snapshot
            {
                Ready = true,
                CpuTemp = 56 + 9 * MathF.Sin(t * 7f) + N() * 2,
                CpuLoad = 34 + 14 * MathF.Sin(t * 5f + 0.5f) + N() * 6,
                CpuClock = 4700 + 150 * MathF.Sin(t * 6f) + N() * 40,
                CpuPower = 58 + 10 * MathF.Sin(t * 5f) + N() * 4,
                GpuTemp = 62 + 10 * MathF.Sin(t * 4f + 1) + N() * 1.5f,
                GpuLoad = 90 + 6 * MathF.Sin(t * 8f) + N() * 3,
                GpuClock = 2780 + 40 * MathF.Sin(t * 3f) + N() * 15,
                GpuPower = 220 + 14 * MathF.Sin(t * 4f) + N() * 6,
                GpuFan = 1450 + 60 * MathF.Sin(t * 2f),
                VramUsed = 7100 + 300 * t, VramTotal = 12288,
                RamUsed = 18 + 0.6f * t, RamTotal = 31.9f,
                RamLoad = 52 + 6 * MathF.Sin(t * 3f) + N(),
                NetDown = 1_400_000 + 900_000 * MathF.Max(0, MathF.Sin(t * 11f)) + N() * 200_000,
                NetUp = 120_000 + 60_000 * N(),
                Disks =
                [
                    new DiskReading
                    {
                        Name = "990 PRO 1TB", Temp = 45 + 2 * MathF.Sin(t * 3f),
                        Read = 8_000_000 + 9_000_000 * MathF.Max(0, MathF.Sin(t * 7f)), Write = 1_500_000 + 1_000_000 * N(),
                        Activity = 9, Used = 61,
                    },
                ],
                Fps = fps, FrameMs = 1000f / fps,
            });
        }
        return h;
    }
    /// Sensörler hazır olmadan önizleme boş kalmasın diye örnek değerler.
    public static readonly Snapshot Snapshot = new()
    {
        Ready = true,
        CpuName = "Ryzen 7 7800X3D", CpuTemp = 64, CpuLoad = 38, CpuClock = 4850, CpuPower = 61,
        GpuName = "RTX 5070", GpuTemp = 71, GpuLoad = 96, GpuClock = 2805, GpuPower = 228, GpuFan = 1480,
        VramUsed = 7300, VramTotal = 12288,
        RamUsed = 18.4f, RamTotal = 31.9f, RamLoad = 58,
        Disks = [new DiskReading { Name = "990 PRO 1TB", Temp = 46, Read = 13_400_000, Write = 2_100_000, Activity = 9, Used = 61 }],
        NetDown = 1_850_000, NetUp = 142_000,
        Fps = 144, FrameMs = 6.9f,
    };
}
