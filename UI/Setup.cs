using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace ShowMyTemps.UI;

/// İlk açılış kurulumu: birkaç soruyla tema, overlay görünümü, gösterilecek değerler, konum ve
/// başlangıç tercihleri seçilir. Her seçim anında uygulanır: pencerenin renkleri yumuşakça değişir,
/// ekrandaki overlay canlı olarak yeni tasarıma geçer ve seçilen köşeye kayar.
internal sealed class SetupForm : Form
{
    private readonly SetupView _view;
    private Tween? _fade;

    public SetupForm(App app)
    {
        Text = Lang.L("ShowMyTemps · Kurulum");
        Icon = AppIcon.Load(32);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Ui.Bg;
        KeyPreview = true;
        ClientSize = new Size(Ui.S(this, 840), Ui.S(this, 580));
        _view = new SetupView(app, this) { Dock = DockStyle.Fill };
        Controls.Add(_view);
        if (Motion.Enabled) Opacity = 0;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateCaption();
        Chrome.Init(this);
    }

    protected override void WndProc(ref Message m)
    {
        if (Chrome.Handle(this, ref m, base.WndProc, Ui.S(this, 66), resizable: false)) return;
        base.WndProc(ref m);
    }

    /// Başlık çubuğunu pencerenin o anki zeminine eşitler (tema değişince çağrılır).
    public void UpdateCaption()
    {
        if (IsHandleCreated) Native.TitleBar(Handle, Ui.Bg, Ui.Text, !Ui.IsLight);
        BackColor = Ui.Bg;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
        _view.Begin();
        if (Opacity < 1)
        {
            _fade = new Tween(0, () => { if (!IsDisposed && _fade != null) Opacity = Math.Min(1.0, _fade.Value); }, Motion.EaseOutQuint);
            _fade.To(1, 320, () => { if (!IsDisposed) Refresh(); });
        }
    }

    /// Kapanırken yumuşakça söner.
    public void CloseSmooth()
    {
        if (!Motion.Enabled) { Close(); return; }
        _fade = new Tween((float)Opacity, () => { if (!IsDisposed && _fade != null) Opacity = Math.Max(0, _fade.Value); });
        _fade.To(0, 220, () => { if (!IsDisposed) Close(); });
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        _view.Key(e.KeyCode);
        base.OnKeyDown(e);
    }
}

internal sealed class SetupView : Control
{
    private const int Steps = 6, Welcome = 0, ThemeStep = 1, LookStep = 2, DataStep = 3, PlaceStep = 4, DoneStep = 5, Final = 6;
    private static readonly int[] PresetIdx = new[] { "klasik", "cam", "oyun", "gosterge", "halka", "neon" }.Select(Presets.IndexOf).ToArray();

    private static readonly (string id, string title, string icon, string desc)[] Groups =
    [
        ("fps", "FPS", "gauge", "Oyunun kare hızı"),
        ("cpu", "İşlemci", "cpu", "Sıcaklık, kullanım, saat"),
        ("gpu", "Ekran kartı", "gpu", "Sıcaklık, kullanım, VRAM"),
        ("ram", "Bellek", "memory-stick", "Kullanım"),
        ("disk", "Diskler", "hard-drive", "Sıcaklık, okuma, yazma"),
        ("net", "Ağ", "network", "İndirme, yükleme"),
    ];

    private readonly App _app;
    private readonly SetupForm _form;
    private Settings St => _app.St;

    // ---- palet: tema seçilince eski renklerden yenisine akar ----
    private readonly record struct Pal(Color Bg, Color Card, Color Line, Color Field, Color Hover, Color Raised,
        Color Text, Color Sub, Color Faint, Color Accent, Color AccentText, bool Light);

    private Pal _palFrom, _palTo;
    private readonly Tween _palT;

    // ---- adımlar ----
    private int _step, _prev = -1, _dir = 1;
    private readonly Tween _trans, _enter, _dot, _pop, _corner, _closeTimer;
    private double _stepStart;
    private bool _drawingPrev, _begun;
    private float _a = 1;
    private string _popKey = "";

    // ---- fare ----
    private readonly List<(string id, RectangleF r, Action click)> _hits = [];
    private readonly Dictionary<string, Tween> _hov = [];
    private string? _hoverId, _pressId;

    // ---- seçimler ----
    private readonly bool[] _groups = new bool[Groups.Length];
    private readonly Tween[] _groupT = new Tween[Groups.Length];
    private int _detail = 1, _cornerFrom, _cornerTo, _vis, _unit, _anim;
    private bool _autostart, _splash;
    private readonly Tween _detailT, _visT, _unitT, _animT, _autoT, _splashT, _langT;

    // ---- önizlemeler ----
    private readonly Bitmap?[] _thumbs = new Bitmap?[PresetIdx.Length];
    private string _thumbKey = "";

    private Graphics _g = null!;
    private readonly Font _fTitle, _fHero, _fSub, _fSmall, _fCard, _fCardSub, _fBtn, _fTag, _fBrand;
    private readonly StringFormat _fmtL, _fmtC, _fmtR, _fmtWrap;

    public SetupView(App app, SetupForm form)
    {
        _app = app;
        _form = form;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);

        _fHero = Ui.Font(20f, true);
        _fTitle = Ui.Font(17f, true);
        _fSub = Ui.Font(10f);
        _fSmall = Ui.Font(8.75f);
        _fCard = Ui.Font(9.5f, true);
        _fCardSub = Ui.Font(8.5f);
        _fBtn = Ui.Font(9.5f, true);
        _fTag = Ui.Font(7.75f, true);
        _fBrand = Ui.Font(9.5f, true);
        _fmtL = Fmt(StringAlignment.Near);
        _fmtC = Fmt(StringAlignment.Center);
        _fmtR = Fmt(StringAlignment.Far);
        _fmtWrap = (StringFormat)StringFormat.GenericTypographic.Clone();

        _palFrom = _palTo = FromUi();
        _palT = new Tween(1, Invalidate, Motion.EaseInOut);
        _trans = new Tween(1, Invalidate, x => x);
        _enter = new Tween(1, Invalidate, x => x);
        _dot = new Tween(0, Invalidate, Motion.EaseOutQuint);
        _pop = new Tween(1, Invalidate, x => x);
        _corner = new Tween(1, Invalidate, Motion.EaseInOut);
        _closeTimer = new Tween(0, () => { }, x => x);
        Wallpaper.Ready += OnWallpaper;
        Wallpaper.Preload();

        // mevcut ayarlardan başla (ilk kurulumda varsayılanlar)
        for (int i = 0; i < Groups.Length; i++)
        {
            _groups[i] = ItemsOf(Groups[i].id, 2).Any(St.IsOn);
            _groupT[i] = new Tween(_groups[i] ? 1 : 0, Invalidate);
        }
        _detail = St.IsOn("gpu.fan") || St.IsOn("disk.read") ? 2 : St.IsOn("cpu.clock") || St.IsOn("gpu.clock") ? 1 : 0;
        _cornerFrom = _cornerTo = app.Overlay.CurrentCorner;
        _vis = St.Visibility;
        _unit = St.Fahrenheit ? 1 : 0;
        _anim = Math.Min(2, St.AnimSpeed);
        _autostart = app.AutostartOn;
        _splash = St.Splash;
        _detailT = new Tween(_detail, Invalidate, Motion.EaseOutQuint);
        _visT = new Tween(_vis, Invalidate, Motion.EaseOutQuint);
        _unitT = new Tween(_unit, Invalidate, Motion.EaseOutQuint);
        _animT = new Tween(_anim, Invalidate, Motion.EaseOutQuint);
        _autoT = new Tween(_autostart ? 1 : 0, Invalidate);
        _splashT = new Tween(_splash ? 1 : 0, Invalidate);
        _langT = new Tween(St.Language == "tr" ? 1 : 0, Invalidate, Motion.EaseOutQuint);
    }

    private void OnWallpaper()
    {
        _thumbKey = "";
        Invalidate();
    }

    private static StringFormat Fmt(StringAlignment a)
    {
        var f = (StringFormat)StringFormat.GenericTypographic.Clone();
        f.Alignment = a;
        f.Trimming = StringTrimming.EllipsisCharacter;
        f.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
        return f;
    }

    private int S(float v) => Ui.S(this, v);
    private float L => S(44);
    private float R => Width - S(44);
    private float ContentTop => S(178);
    private float FooterTop => Height - S(78);

    /// Pencere görününce ilk adımın elemanları sırayla belirmeye başlar.
    public void Begin()
    {
        _begun = true;
        _stepStart = Motion.NowMs + 180;
        _enter.Snap(0);
        _enter.To(1, 1500);
    }

    // ================= palet =================

    private static Pal FromUi() => new(Ui.Bg, Ui.Card, Ui.Line, Ui.Field, Ui.FieldHover, Ui.Raised,
        Ui.Text, Ui.Sub, Ui.Faint, Ui.Accent, Ui.AccentText, Ui.IsLight);

    private Pal P
    {
        get
        {
            float t = _palT.Value;
            if (t >= 1) return _palTo;
            var a = _palFrom;
            var b = _palTo;
            Color M(Color x, Color y) => Ui.Mix(x, y, t);
            return new Pal(M(a.Bg, b.Bg), M(a.Card, b.Card), M(a.Line, b.Line), M(a.Field, b.Field), M(a.Hover, b.Hover),
                M(a.Raised, b.Raised), M(a.Text, b.Text), M(a.Sub, b.Sub), M(a.Faint, b.Faint), M(a.Accent, b.Accent),
                t < 0.5f ? a.AccentText : b.AccentText, t < 0.5f ? a.Light : b.Light);
        }
    }

    private void ApplyLook()
    {
        _palFrom = P;
        Ui.ApplyLook(St.UiTone, St.UiAccent);
        _palTo = FromUi();
        _palT.Snap(0);
        _palT.To(1, 420, _form.UpdateCaption);
        _app.QueueSave();
    }

    // ================= yardımcılar =================

    private static float Clamp01(float x) => Math.Clamp(x, 0, 1);

    private static float Spring(float x, float c = 1.7f)
    {
        x = Clamp01(x);
        float c3 = c + 1;
        return 1 + c3 * MathF.Pow(x - 1, 3) + c * MathF.Pow(x - 1, 2);
    }

    /// Adıma girişte elemanların sırayla belirmesi (0..1).
    private float In(int order)
    {
        if (_drawingPrev || !Motion.Enabled || !_begun) return _begun || !Motion.Enabled ? 1 : 0;
        double t = (Motion.NowMs - _stepStart - order * 42) / 430.0;
        return Motion.EaseOutQuint(Clamp01((float)t));
    }

    private float Since(double ms) => (float)(Motion.NowMs - _stepStart - ms);

    private Color F(Color c, float a = 1) => Color.FromArgb((int)Math.Clamp(c.A * _a * a, 0, 255), c.R, c.G, c.B);

    private void Txt(string s, Font f, Color c, float x, float y, float a = 1, StringFormat? fmt = null, float width = 0)
    {
        if (a * _a <= 0.004f) return;
        s = Lang.L(s);
        using var b = new SolidBrush(F(c, a));
        if (width > 0) _g.DrawString(s, f, b, new RectangleF(x, y, width, f.GetHeight(_g) * 1.6f), fmt ?? _fmtL);
        else _g.DrawString(s, f, b, x, y, fmt ?? _fmtL);
    }

    private void Spaced(string s, Font f, Color c, float x, float y, float a)
    {
        if (a * _a <= 0.004f) return;
        using var b = new SolidBrush(F(c, a));
        foreach (char ch in Lang.L(s))
        {
            string cs = ch.ToString();
            _g.DrawString(cs, f, b, x, y, _fmtL);
            x += _g.MeasureString(cs, f, PointF.Empty, _fmtL).Width + S(1.6f);
        }
    }

    private void FillR(Color c, RectangleF r, float rad, float a = 1)
    {
        using var p = Ui.Round(r, rad);
        using var b = new SolidBrush(F(c, a));
        _g.FillPath(b, p);
    }

    private void StrokeR(Color c, RectangleF r, float rad, float w = 1, float a = 1)
    {
        using var p = Ui.Round(r, rad);
        using var pen = new Pen(F(c, a), w);
        _g.DrawPath(pen, p);
    }

    private void Hit(string id, RectangleF r, Action click)
    {
        if (_drawingPrev || _trans.Running) return;
        _hits.Add((id, r, click));
    }

    private float H(string id) => _hov.TryGetValue(id, out var t) ? t.Value : 0;

    private Tween HovT(string id)
    {
        if (!_hov.TryGetValue(id, out var t))
        {
            t = new Tween(0, Invalidate);
            _hov[id] = t;
        }
        return t;
    }

    private void Pop(string key)
    {
        _popKey = key;
        _pop.Snap(0);
        _pop.To(1, 520);
    }

    private float PopOf(string key) => key == _popKey ? Spring(_pop.Value, 2.2f) : 1;

    // ================= çizim =================

    protected override void OnPaint(PaintEventArgs e)
    {
        _g = e.Graphics;
        var p = P;
        _g.Clear(p.Bg);
        _g.SmoothingMode = SmoothingMode.AntiAlias;
        _g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        _g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        _g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        _hits.Clear();
        _a = 1;
        DrawChrome(p);

        bool moving = _trans.Running;
        float t = moving ? _trans.Value : 1;
        if (moving && _prev >= 0)
        {
            // giden adım: yana kayarak söner
            float o = Motion.EaseOut(Clamp01(t / 0.5f));
            _a = 1 - o;
            if (_a > 0.01f)
            {
                _drawingPrev = true;
                var st = _g.Save();
                _g.TranslateTransform(-_dir * S(44) * Motion.EaseOut(Clamp01(t / 0.7f)), 0);
                DrawStep(_prev, p);
                _g.Restore(st);
                _drawingPrev = false;
            }
        }
        // gelen adım: hafifçe yandan gelir, elemanları sırayla yükselir
        _a = 1;
        var st2 = _g.Save();
        if (moving) _g.TranslateTransform(_dir * S(28) * (1 - Motion.EaseOutQuint(t)), 0);
        DrawStep(_step, p);
        _g.Restore(st2);

        DrawFooter(p);
    }

    private void DrawStep(int step, Pal p)
    {
        switch (step)
        {
            case Welcome: DrawWelcome(p); break;
            case ThemeStep: DrawTheme(p); break;
            case LookStep: DrawLook(p); break;
            case DataStep: DrawData(p); break;
            case PlaceStep: DrawPlace(p); break;
            case DoneStep: DrawDone(p); break;
            default: DrawFinal(p); break;
        }
    }

    private void DrawChrome(Pal p)
    {
        float m = S(18);
        WindowButtons(p);
        Brand.DrawMark(_g, new RectangleF(L, S(24), m, m));
        Txt("ShowMyTemps", _fBrand, p.Text, L + m + S(9), S(24) + m / 2 - _fBrand.GetHeight(_g) / 2);
        if (_step < DoneStep && !(_trans.Running && _step == Final))
        {
            string skip = Lang.L("Kurulumu atla");
            float w = _g.MeasureString(skip, _fSmall, PointF.Empty, _fmtL).Width;
            var r = new RectangleF(R - w - S(10) - S(84), S(18), w + S(20), S(30));
            float h = H("skip");
            if (h > 0) FillR(p.Hover, r, S(7), h);
            Txt(skip, _fSmall, Ui.Mix(p.Sub, p.Text, h), r.X + S(10), r.Y + (r.Height - _fSmall.GetHeight(_g)) / 2);
            _hits.Add(("skip", r, Skip));
            if (_step == Welcome && !_trans.Running)
            {
                // dil: ilk açılış İngilizce; buradan hemen değiştirilebilir, her yazı anında çevrilir
                Seg(p, "lang", ["English", "Türkçe"], new RectangleF(r.X - S(200), S(17), S(186), S(32)), _langT, 1, i =>
                {
                    string code = i == 0 ? "en" : "tr";
                    if (code == St.Language) return;
                    St.Language = code;
                    St.DecimalDot = St.PercentAfter = code != "tr";
                    Lang.Apply(code);
                    _langT.To(i, 260);
                    _form.Text = Lang.L("ShowMyTemps · Kurulum");
                    _thumbKey = "";
                    _app.Changed();
                    Invalidate();
                });
            }
        }
    }

    /// Sağ üstte küçült ve kapat düğmeleri (Windows'un başlık çubuğu yerine).
    private void WindowButtons(Pal p)
    {
        float bw = S(46);
        var glyphs = new[] { Chrome.Glyph.Minimize, Chrome.Glyph.Close };
        for (int i = 0; i < 2; i++)
        {
            var cell = new RectangleF(Width - bw * (2 - i) - S(8), S(10), bw, S(46));
            string id = i == 0 ? "wmin" : "wclose";
            Chrome.DrawButton(_g, glyphs[i], cell, H(id), _pressId == id, DeviceDpi / 96f * Ui.Scale, p.Text, p.Hover);
            _hits.Add((id, cell, i == 0 ? () => _form.WindowState = FormWindowState.Minimized : _form.Close));
        }
    }

    protected override void WndProc(ref Message m)
    {
        // üst kısımda düğme olmayan yerler pencereyi taşır
        if (m.Msg == Chrome.WM_NCHITTEST)
        {
            var pt = PointToClient(Chrome.ScreenPoint(m.LParam));
            if (pt.Y < S(66) && HitAt(pt) == null)
            {
                m.Result = Chrome.HTTRANSPARENT;
                return;
            }
        }
        base.WndProc(ref m);
    }

    private void Head(Pal p, string tag, string title, string sub)
    {
        float e0 = In(0), e1 = In(1), e2 = In(2);
        Spaced(tag, _fTag, p.Accent, L, S(78) + (1 - e0) * S(10), e0);
        Txt(title, _fTitle, p.Text, L - S(1), S(98) + (1 - e1) * S(12), e1);
        Txt(sub, _fSub, p.Sub, L, S(140) + (1 - e2) * S(10), e2, _fmtL, R - L);
    }

    private void DrawFooter(Pal p)
    {
        if (_step == Final)
        {
            // son sahneye geçerken alt çubuk söner
            if (!_trans.Running) return;
            _a = 1 - Motion.EaseOut(Clamp01(_trans.Value / 0.4f));
            if (_a <= 0.01f) { _a = 1; return; }
        }
        float y = FooterTop;
        using (var line = new Pen(F(Color.FromArgb(p.Light ? 255 : 160, p.Line))))
            _g.DrawLine(line, 0, y, Width, y);

        // adım noktaları: etkin olan uzayıp vurgu rengine döner
        float pos = _dot.Value, x = L, cy = y + S(39);
        for (int i = 0; i < Steps; i++)
        {
            float act = Math.Max(0, 1 - Math.Abs(pos - i));
            float w = S(6) + S(16) * act;
            FillR(Ui.Mix(Color.FromArgb(110, p.Sub), p.Accent, act), new RectangleF(x, cy - S(3), w, S(6)), S(3));
            x += w + S(6);
        }

        string next = Lang.L(_step == Welcome ? "Başlayalım" : _step == DoneStep ? "Bitir" : "Devam");
        float bw = Math.Max(S(120), _g.MeasureString(next, _fBtn, PointF.Empty, _fmtL).Width + S(44));
        var nr = new RectangleF(R - bw, y + S(20), bw, S(38));
        Button("next", next, nr, true, Next);
        if (_step > Welcome)
        {
            var br = new RectangleF(nr.X - S(102), nr.Y, S(92), nr.Height);
            Button("back", "Geri", br, false, Back);
        }
        _a = 1;
    }

    private void Button(string id, string text, RectangleF r, bool primary, Action click)
    {
        var p = P;
        float h = H(id);
        bool press = _pressId == id;
        float th = _fBtn.GetHeight(_g);
        if (primary)
        {
            var c = Ui.Mix(p.Accent, p.Light ? Color.Black : Color.White, 0.1f * h);
            if (press) c = Ui.Mix(p.Accent, Color.Black, 0.14f);
            FillR(c, r, S(8));
            Txt(text, _fBtn, p.AccentText, r.X, r.Y + (r.Height - th) / 2, 1, _fmtC, r.Width);
        }
        else
        {
            if (h > 0 || press) FillR(press ? p.Field : p.Hover, r, S(8), press ? 1 : h);
            Txt(text, _fBtn, Ui.Mix(p.Sub, p.Text, h), r.X, r.Y + (r.Height - th) / 2, 1, _fmtC, r.Width);
        }
        if (_step != Final) _hits.Add((id, r, click));
    }

    private void Badge(Pal p, PointF c, string key, float a)
    {
        float pop = PopOf(key);
        float d = S(20) * pop;
        if (d <= 0.5f) return;
        var r = new RectangleF(c.X - d / 2, c.Y - d / 2, d, d);
        using (var b = new SolidBrush(F(p.Accent, a))) _g.FillEllipse(b, r);
        using var pen = new Pen(F(p.AccentText, a), Math.Max(1.4f, S(1.7f)))
        {
            StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round,
        };
        _g.DrawLines(pen,
        [
            new PointF(r.X + d * 0.28f, r.Y + d * 0.52f),
            new PointF(r.X + d * 0.44f, r.Y + d * 0.67f),
            new PointF(r.X + d * 0.73f, r.Y + d * 0.36f),
        ]);
    }

    // ---------- 0: hoş geldin ----------

    private void DrawWelcome(Pal p)
    {
        float cx = Width / 2f;
        float e0 = In(0);
        float size = S(96);
        var box = new RectangleF(cx - size / 2, S(122) + (1 - e0) * S(16), size, size);
        float[] grow = new float[3];
        for (int i = 0; i < 3; i++)
            grow[i] = _drawingPrev || !Motion.Enabled ? 1 : Spring((Since(260 + i * 95)) / 560f);
        Brand.DrawMark(_g, box, _a * e0, grow);

        float e1 = In(3), e2 = In(4), e3 = In(5);
        Txt("Hoş geldin", _fHero, p.Text, 0, S(246) + (1 - e1) * S(12), e1, _fmtC, Width);
        Txt("Birkaç kısa soruyla ShowMyTemps'i sana göre ayarlayalım.", _fSub, p.Sub, 0, S(292) + (1 - e2) * S(10), e2, _fmtC, Width);
        Txt("Hepsini sonra Ayarlar'dan değiştirebilirsin.", _fSmall, p.Faint, 0, S(318) + (1 - e3) * S(10), e3, _fmtC, Width);

        // seçeceklerinin küçük bir özeti: dört adım, dört simge
        string[] icons = ["palette", "panels-top-left", "activity", "move"];
        string[] names = ["Tema", "Overlay", "Değerler", "Konum"];
        float gap = S(26), iw = S(78);
        float total = icons.Length * iw + (icons.Length - 1) * gap, x0 = cx - total / 2;
        for (int i = 0; i < icons.Length; i++)
        {
            float e = In(6 + i);
            float x = x0 + i * (iw + gap), y = S(366) + (1 - e) * S(12);
            var c = new RectangleF(x + (iw - S(40)) / 2, y, S(40), S(40));
            FillR(p.Card, c, S(12), e);
            StrokeR(p.Line, c, S(12), 1, e);
            Icons.Draw(_g, icons[i], RectangleF.Inflate(c, -S(11), -S(11)), F(p.Sub, e), 2f);
            Txt(names[i], _fSmall, p.Sub, x, y + S(48), e, _fmtC, iw);
        }
    }

    // ---------- 1: tema ----------

    private void DrawTheme(Pal p)
    {
        Head(p, "TEMA", "Hangi tema?", "Pencerenin renkleri. Seçtiğin an burada görürsün.");
        var tones = Ui.Tones;
        const int cols = 3;
        float gap = S(14), cw = (R - L - gap * (cols - 1)) / cols, ch = S(116);
        for (int i = 0; i < tones.Length; i++)
        {
            float e = In(3 + i);
            int col = i % cols, row = i / cols;
            var r = new RectangleF(L + col * (cw + gap), ContentTop + row * (ch + gap) + (1 - e) * S(14), cw, ch);
            string id = "tone" + i;
            int idx = i;
            ToneCard(p, tones[i], r, e, tones[i].Id == St.UiTone, id);
            Hit(id, r, () =>
            {
                if (St.UiTone == tones[idx].Id) return;
                St.UiTone = tones[idx].Id;
                Pop(id);
                ApplyLook();
            });
        }

        // vurgu rengi
        float ea = In(10);
        float ay = ContentTop + 2 * (ch + gap) + S(10) + (1 - ea) * S(10);
        Txt("Vurgu rengi", _fCard, p.Text, L, ay + S(3), ea);
        float d = S(24), sp = S(12), x = L + S(118);
        int sel = St.UiAccent.StartsWith('#') ? Ui.Accents.Length : Math.Max(0, Array.FindIndex(Ui.Accents, a => a.Id == St.UiAccent));
        for (int j = 0; j <= Ui.Accents.Length; j++)
        {
            var c = new RectangleF(x + j * (d + sp), ay, d, d);
            string id = "acc" + j;
            float h = H(id);
            bool custom = j == Ui.Accents.Length;
            if (!custom)
            {
                using var b = new SolidBrush(F(Ui.AccentColor(Ui.Accents[j].Id), ea));
                _g.FillEllipse(b, c);
                if (Ui.Accents[j].Id == "sistem")
                    using (var ring = new Pen(F(Color.FromArgb(160, 255, 255, 255), ea), Math.Max(1f, S(1.2f))))
                        _g.DrawEllipse(ring, RectangleF.Inflate(c, -S(6), -S(6)));
            }
            else
            {
                bool has = St.UiAccent.StartsWith('#');
                using (var b = new SolidBrush(F(has ? Ui.AccentColor(St.UiAccent) : p.Field, ea))) _g.FillEllipse(b, c);
                if (!has)
                {
                    using var pen = new Pen(F(p.Sub, ea), Math.Max(1.2f, S(1.4f)));
                    float mx = c.X + d / 2, my = c.Y + d / 2, l = S(5);
                    _g.DrawLine(pen, mx - l, my, mx + l, my);
                    _g.DrawLine(pen, mx, my - l, mx, my + l);
                }
            }
            if (j == sel || h > 0.01f)
            {
                float grow = j == sel ? S(3.5f) * PopOf(id) : S(3);
                using var pen = new Pen(F(j == sel ? p.Text : p.Faint, ea * (j == sel ? 1 : h)), Math.Max(1.4f, S(1.6f)));
                _g.DrawEllipse(pen, RectangleF.Inflate(c, grow, grow));
            }
            int jj = j;
            Hit(id, RectangleF.Inflate(c, S(5), S(5)), () =>
            {
                if (jj < Ui.Accents.Length) St.UiAccent = Ui.Accents[jj].Id;
                else
                {
                    using var dlg = new ColorDialog { FullOpen = true, AnyColor = true, Color = Ui.Accent };
                    if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                    St.UiAccent = Theme.ToHex(dlg.Color);
                }
                Pop(id);
                ApplyLook();
            });
        }
    }

    /// Bir tonun küçük pencere çizimi: başlık şeridi, iki satır, birinde vurgu renginde anahtar.
    private void ToneCard(Pal p, Ui.Tone t, RectangleF r, float e, bool sel, string id)
    {
        float h = H(id);
        r.Y -= h * S(2);
        FillR(p.Card, r, S(12), e);
        StrokeR(sel ? p.Accent : Ui.Mix(p.Line, p.Sub, h * 0.6f), RectangleF.Inflate(r, -0.5f, -0.5f), S(12), sel ? S(2) : 1, e);

        var m = new RectangleF(r.X + S(10), r.Y + S(10), r.Width - S(20), r.Height - S(44));
        FillR(t.Bg, m, S(7), e);
        // üst şerit
        using (var clip = Ui.Round(m, S(7)))
        {
            var st = _g.Save();
            _g.SetClip(clip, CombineMode.Intersect);
            using (var sb = new SolidBrush(F(t.Side, e))) _g.FillRectangle(sb, m.X, m.Y, m.Width, S(15));
            using (var lb = new SolidBrush(F(t.Line, e))) _g.FillRectangle(lb, m.X, m.Y + S(15), m.Width, 1);
            _g.Restore(st);
        }
        FillR(Brand.Accent, new RectangleF(m.X + S(7), m.Y + S(5), S(5), S(5)), S(1.5f), e);
        FillR(t.Sub, new RectangleF(m.X + S(18), m.Y + S(6), S(20), S(3)), S(1.5f), e);
        FillR(t.Faint, new RectangleF(m.X + S(42), m.Y + S(6), S(16), S(3)), S(1.5f), e);
        // satırlar
        var accent = Ui.AccentColor(St.UiAccent);
        if (t.Light && accent.GetBrightness() > 0.62f) accent = Ui.Mix(accent, Color.Black, 0.18f);
        for (int i = 0; i < 2; i++)
        {
            var row = new RectangleF(m.X + S(8), m.Y + S(21) + i * S(19), m.Width - S(16), S(15));
            FillR(t.Card, row, S(4), e);
            FillR(t.Text, new RectangleF(row.X + S(6), row.Y + S(4), S(34 - i * 8), S(3)), S(1.5f), e * 0.9f);
            FillR(t.Sub, new RectangleF(row.X + S(6), row.Y + S(9), S(22), S(2.5f)), S(1.2f), e * 0.8f);
            var tg = new RectangleF(row.Right - S(22), row.Y + S(4), S(16), S(8));
            FillR(i == 0 ? accent : t.Field, tg, S(4), e);
            float kx = i == 0 ? tg.Right - S(7) : tg.X + S(1);
            using var kb = new SolidBrush(F(i == 0 ? (accent.GetBrightness() > 0.55f ? Color.FromArgb(30, 26, 20) : Color.White) : t.Sub, e));
            _g.FillEllipse(kb, kx, tg.Y + S(1), S(6), S(6));
        }
        Txt(t.Name, _fCard, p.Text, r.X + S(12), r.Bottom - S(28), e);
        if (sel) Badge(p, new PointF(r.Right - S(20), r.Bottom - S(20)), id, e);
    }

    // ---------- 2: overlay görünümü ----------

    private void DrawLook(Pal p)
    {
        Head(p, "OVERLAY", "Overlay nasıl görünsün?", "Oyunun üstünde duran küçük panel. Ekranın köşesinde canlı olarak değişir.");
        const int cols = 3;
        float gap = S(14), cw = (R - L - gap * (cols - 1)) / cols, ch = S(136);
        var thumb = new Size((int)(cw - S(16)), (int)(ch - S(46)));
        EnsureThumbs(thumb);
        for (int i = 0; i < PresetIdx.Length; i++)
        {
            float e = In(3 + i);
            int col = i % cols, row = i / cols;
            string id = "look" + i;
            float h = H(id);
            var r = new RectangleF(L + col * (cw + gap), ContentTop + row * (ch + gap) + (1 - e) * S(14) - h * S(2), cw, ch);
            var preset = Presets.All[PresetIdx[i]];
            bool sel = preset.Matches(St);
            FillR(p.Card, r, S(12), e);
            StrokeR(sel ? p.Accent : Ui.Mix(p.Line, p.Sub, h * 0.6f), RectangleF.Inflate(r, -0.5f, -0.5f), S(12), sel ? S(2) : 1, e);
            var tr = new RectangleF(r.X + S(8), r.Y + S(8), thumb.Width, thumb.Height);
            DrawThumb(_thumbs[i], tr, e);
            Txt(preset.Name, _fCard, p.Text, r.X + S(12), r.Bottom - S(30), e);
            if (sel) Badge(p, new PointF(r.Right - S(20), r.Bottom - S(21)), id, e);
            Hit(id, r, () =>
            {
                Pop(id);
                _app.ApplyPreset(preset);
                Invalidate();
            });
        }
    }

    private void EnsureThumbs(Size size)
    {
        var sb = new System.Text.StringBuilder($"{size.Width}x{size.Height}|{Wallpaper.Image != null}|{St.Fahrenheit}|{St.Language}|");
        foreach (var it in St.Items) sb.Append(it.On ? '1' : '0');
        string key = sb.ToString();
        if (key == _thumbKey && _thumbs[0] != null) return;
        _thumbKey = key;
        for (int i = 0; i < PresetIdx.Length; i++)
        {
            _thumbs[i]?.Dispose();
            try { _thumbs[i] = PresetGrid.RenderThumb(Presets.All[PresetIdx[i]], St, size, DeviceDpi / 96f * Ui.Scale, S(8)); }
            catch { _thumbs[i] = null; }
        }
    }

    private void DrawThumb(Bitmap? bmp, RectangleF r, float e)
    {
        float a = _a * e;
        using var path = Ui.Round(r, S(7));
        if (bmp == null)
        {
            using var ph = new SolidBrush(F(P.Field, e));
            _g.FillPath(ph, path);
            return;
        }
        if (a >= 0.995f)
        {
            using var tb = new TextureBrush(bmp, WrapMode.Clamp);
            tb.TranslateTransform(r.X, r.Y);
            _g.FillPath(tb, path);
            return;
        }
        using var ia = new ImageAttributes();
        ia.SetColorMatrix(new ColorMatrix { Matrix33 = Clamp01(a) });
        var st = _g.Save();
        _g.SetClip(path, CombineMode.Intersect);
        _g.DrawImage(bmp, new Rectangle((int)r.X, (int)r.Y, bmp.Width, bmp.Height), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
        _g.Restore(st);
    }

    // ---------- 3: gösterilecek değerler ----------

    private static string[] ItemsOf(string group, int detail) => group switch
    {
        "fps" => ["fps"],
        "cpu" => detail == 0 ? ["cpu.temp", "cpu.load"] : ["cpu.temp", "cpu.load", "cpu.clock", "cpu.power"],
        "gpu" => detail switch
        {
            0 => ["gpu.temp", "gpu.load"],
            1 => ["gpu.temp", "gpu.load", "gpu.clock", "gpu.power", "gpu.vram"],
            _ => ["gpu.temp", "gpu.load", "gpu.clock", "gpu.power", "gpu.vram", "gpu.fan"],
        },
        "ram" => ["ram.load"],
        "disk" => detail >= 2 ? ["disk.temp", "disk.read", "disk.write"] : ["disk.temp"],
        "net" => ["net.down", "net.up"],
        _ => [],
    };

    private void ApplyGroups()
    {
        var all = Groups.SelectMany(g => ItemsOf(g.id, 2)).ToHashSet();
        var on = new HashSet<string>();
        for (int i = 0; i < Groups.Length; i++)
            if (_groups[i])
                foreach (var id in ItemsOf(Groups[i].id, _detail)) on.Add(id);
        foreach (var it in St.Items)
            if (all.Contains(it.Id)) it.On = on.Contains(it.Id);
        _app.Changed(hub: true);
    }

    private void DrawData(Pal p)
    {
        Head(p, "DEĞERLER", "Neleri görmek istersin?", "Seçtiklerin overlay'de görünür. Sonra Veriler sekmesinden tek tek de değiştirebilirsin.");
        const int cols = 3;
        float gap = S(14), cw = (R - L - gap * (cols - 1)) / cols, ch = S(74);
        for (int i = 0; i < Groups.Length; i++)
        {
            float e = In(3 + i);
            int col = i % cols, row = i / cols;
            string id = "grp" + i;
            float h = H(id), on = _groupT[i].Value;
            var r = new RectangleF(L + col * (cw + gap), ContentTop + row * (ch + gap) + (1 - e) * S(14) - h * S(2), cw, ch);
            FillR(Ui.Mix(p.Card, p.Hover, h * 0.5f), r, S(12), e);
            var edge = Ui.Mix(Ui.Mix(p.Line, p.Sub, h * 0.6f), Color.FromArgb(190, p.Accent), on);
            StrokeR(edge, RectangleF.Inflate(r, -0.5f, -0.5f), S(12), 1 + S(0.5f) * on, e);

            var ic = new RectangleF(r.X + S(14), r.Y + (ch - S(38)) / 2, S(38), S(38));
            using (var ib = new SolidBrush(F(Ui.Mix(p.Field, Ui.Mix(p.Card, p.Accent, 0.2f), on), e))) _g.FillEllipse(ib, ic);
            Icons.Draw(_g, Groups[i].icon, RectangleF.Inflate(ic, -S(10), -S(10)), F(Ui.Mix(p.Sub, p.Accent, on), e), 2f);

            Txt(Groups[i].title, _fCard, p.Text, ic.Right + S(12), r.Y + S(19), e);
            Txt(Groups[i].desc, _fCardSub, p.Sub, ic.Right + S(12), r.Y + S(40), e, _fmtL, r.Right - ic.Right - S(52));

            // onay kutusu: dolgu büyür, işaret çizilir
            var cb = new RectangleF(r.Right - S(34), r.Y + (ch - S(20)) / 2, S(20), S(20));
            if (on < 1) StrokeR(Color.FromArgb((int)(220 * (1 - on)), p.Sub), cb, S(5), Math.Max(1.2f, S(1.4f)), e);
            if (on > 0.01f)
            {
                float sc = 0.6f + 0.4f * on;
                var fr = new RectangleF(cb.X + cb.Width * (1 - sc) / 2, cb.Y + cb.Height * (1 - sc) / 2, cb.Width * sc, cb.Height * sc);
                FillR(p.Accent, fr, S(5), e * Math.Min(1, on * 1.5f));
                float drawn = Clamp01((on - 0.35f) / 0.65f);
                if (drawn > 0)
                {
                    PointF p0 = new(cb.X + S(5), cb.Y + S(10.5f)), p1 = new(cb.X + S(8.5f), cb.Y + S(14)), p2 = new(cb.X + S(15), cb.Y + S(6.5f));
                    float l1 = Dist(p0, p1), l2 = Dist(p1, p2), len = (l1 + l2) * drawn;
                    using var pen = new Pen(F(p.AccentText, e), Math.Max(1.4f, S(1.7f))) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                    if (len <= l1) _g.DrawLine(pen, p0, Lerp(p0, p1, len / l1));
                    else _g.DrawLines(pen, [p0, p1, Lerp(p1, p2, (len - l1) / l2)]);
                }
            }
            int idx = i;
            Hit(id, r, () =>
            {
                _groups[idx] = !_groups[idx];
                if (!_groups.Any(x => x)) { _groups[idx] = true; return; } // en az biri açık kalsın
                _groupT[idx].To(_groups[idx] ? 1 : 0, 240);
                ApplyGroups();
            });
        }

        // ayrıntı düzeyi
        float ed = In(10);
        float dy = ContentTop + 2 * (ch + gap) + S(14) + (1 - ed) * S(10);
        Txt("Ne kadar ayrıntı?", _fCard, p.Text, L, dy + S(9), ed);
        Txt("Saat hızı, güç, VRAM, fan ve disk hızları", _fCardSub, p.Sub, L, dy + S(30), ed);
        Seg(p, "detail", ["Sade", "Dengeli", "Ayrıntılı"], new RectangleF(R - S(330), dy + S(6), S(330), S(36)), _detailT, ed, i =>
        {
            _detail = i;
            _detailT.To(i, 280);
            ApplyGroups();
        });
    }

    private static float Dist(PointF a, PointF b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    private static PointF Lerp(PointF a, PointF b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    /// Kayan seçimli parça düğmesi (çizimi bu görünümün içinde).
    private void Seg(Pal p, string id, string[] items, RectangleF r, Tween pill, float e, Action<int> pick)
    {
        FillR(p.Field, r, S(9), e);
        StrokeR(p.Line, RectangleF.Inflate(r, -0.5f, -0.5f), S(9), 1, e);
        float inset = S(3), w = (r.Width - inset * 2) / items.Length;
        float pos = pill.Value;
        var pr = new RectangleF(r.X + inset + pos * w, r.Y + inset, w, r.Height - inset * 2);
        FillR(p.Raised, pr, S(7), e);
        float th = _fCardSub.GetHeight(_g);
        for (int i = 0; i < items.Length; i++)
        {
            var cr = new RectangleF(r.X + inset + i * w, r.Y + inset, w, r.Height - inset * 2);
            string cid = id + i;
            float near = Math.Max(0, 1 - Math.Abs(pos - i));
            var color = Ui.Mix(Ui.Mix(p.Sub, p.Text, H(cid)), p.Text, near);
            Txt(items[i], _fCard, color, cr.X, cr.Y + (cr.Height - th) / 2 - S(1), e, _fmtC, cr.Width);
            int ii = i;
            Hit(cid, cr, () => pick(ii));
        }
    }

    // ---------- 4: konum ----------

    private RectangleF ScreenRect()
    {
        float w = S(396), h = S(222);
        return new RectangleF(L, ContentTop + S(4), w, h);
    }

    private RectangleF CornerPanel(RectangleF scr, int corner)
    {
        float w = S(74), h = S(50), m = S(10);
        float x = corner is 0 or 2 ? scr.X + m : scr.Right - m - w;
        float y = corner is 0 or 1 ? scr.Y + m : scr.Bottom - m - h;
        return new RectangleF(x, y, w, h);
    }

    private void DrawPlace(Pal p)
    {
        Head(p, "KONUM", "Ekranın neresinde dursun?", "Bir köşe seç; overlay hemen oraya kayar. Sonra sürükleyerek de taşıyabilirsin.");
        float e = In(3);
        var scr = ScreenRect();
        scr.Y += (1 - e) * S(14);

        // monitör: çerçeve, ekran, ayak
        var bezel = RectangleF.Inflate(scr, S(8), S(8));
        FillR(p.Light ? Color.FromArgb(40, 40, 44) : Color.FromArgb(12, 12, 13), bezel, S(12), e);
        StrokeR(p.Light ? Color.FromArgb(70, 0, 0, 0) : Color.FromArgb(40, 255, 255, 255), bezel, S(12), 1, e);
        using (var sp = Ui.Round(scr, S(5)))
        {
            var st = _g.Save();
            _g.SetClip(sp, CombineMode.Intersect);
            if (_a * e >= 0.99f && Wallpaper.Image != null)
                Wallpaper.DrawCover(_g, Rectangle.Round(scr), 0.5f, 0.5f, 0.12f);
            else
            {
                using var gb = new LinearGradientBrush(scr, F(Color.FromArgb(70, 82, 98), e), F(Color.FromArgb(26, 28, 34), e), 90f);
                _g.FillRectangle(gb, scr);
            }
            _g.Restore(st);
        }
        var standColor = p.Light ? Color.FromArgb(150, 146, 140) : Ui.Mix(p.Raised, p.Line, 0.4f);
        using (var neck = new GraphicsPath())
        {
            float nx = scr.X + scr.Width / 2, ny = bezel.Bottom;
            neck.AddPolygon([new PointF(nx - S(22), ny), new PointF(nx + S(22), ny), new PointF(nx + S(30), ny + S(18)), new PointF(nx - S(30), ny + S(18))]);
            using var nb = new SolidBrush(F(standColor, e));
            _g.FillPath(nb, neck);
        }
        var foot = new RectangleF(scr.X + scr.Width / 2 - S(76), bezel.Bottom + S(17), S(152), S(7));
        FillR(standColor, foot, S(3.5f), e);

        // köşeler: üstüne gelince hayalet bir panel görünür; seçilen köşeye panel kayarak gider
        for (int c = 0; c < 4; c++)
        {
            string id = "corner" + c;
            var quad = new RectangleF(c is 0 or 2 ? scr.X : scr.X + scr.Width / 2, c is 0 or 1 ? scr.Y : scr.Y + scr.Height / 2, scr.Width / 2, scr.Height / 2);
            float h = H(id);
            if (h > 0.01f && c != _cornerTo)
            {
                using var dash = new Pen(F(Color.FromArgb(200, 255, 255, 255), e * h), Math.Max(1f, S(1.2f))) { DashStyle = DashStyle.Dash };
                using var gp = Ui.Round(CornerPanel(scr, c), S(5));
                _g.DrawPath(dash, gp);
            }
            int cc = c;
            Hit(id, quad, () =>
            {
                if (cc == _cornerTo) return;
                var from = CurrentPanelPos(scr);
                _cornerFrom = _cornerTo;
                _cornerTo = cc;
                _cornerPos = from.Location;
                _corner.Snap(0);
                _corner.To(1, 460);
                _app.Overlay.MoveToCorner(cc);
            });
        }
        var panel = CurrentPanelPos(scr);
        MiniOverlay(p, panel, e);

        // sağ sütun: ne zaman görünsün
        float x = scr.Right + S(52), w = R - x;
        float e2 = In(4), e3 = In(5), e4 = In(6);
        Txt("Ne zaman görünsün?", _fCard, p.Text, x, ContentTop + S(2) + (1 - e2) * S(10), e2);
        Radio(p, "vis0", 0, "Her zaman", "Masaüstünde de görünür", new RectangleF(x, ContentTop + S(32) + (1 - e3) * S(12), w, S(66)), e3);
        Radio(p, "vis1", 1, "Sadece oyunlarda", "Tam ekran bir uygulama öndeyken", new RectangleF(x, ContentTop + S(110) + (1 - e4) * S(12), w, S(66)), e4);
    }

    private PointF _cornerPos;

    private RectangleF CurrentPanelPos(RectangleF scr)
    {
        var to = CornerPanel(scr, _cornerTo);
        float t = _corner.Value;
        if (t >= 1 || _drawingPrev) return to;
        var from = new RectangleF(_cornerPos.X == 0 && _cornerPos.Y == 0 ? CornerPanel(scr, _cornerFrom).Location : _cornerPos, to.Size);
        return new RectangleF(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t, to.Width, to.Height);
    }

    /// Ekran çiziminin içindeki küçük overlay: koyu panel, birkaç satır ve kehribar çubuklar.
    private void MiniOverlay(Pal p, RectangleF r, float e)
    {
        FillR(Color.FromArgb(225, 22, 21, 20), r, S(5), e);
        StrokeR(Color.FromArgb(40, 255, 255, 255), r, S(5), 1, e);
        for (int i = 0; i < 3; i++)
        {
            float y = r.Y + S(9) + i * S(13);
            FillR(Color.FromArgb(150, 146, 140), new RectangleF(r.X + S(7), y, S(12), S(3)), S(1.5f), e);
            FillR(Color.FromArgb(240, 237, 232), new RectangleF(r.Right - S(22), y - S(1), S(15), S(5)), S(2), e);
            FillR(Color.FromArgb(40, 255, 255, 255), new RectangleF(r.X + S(7), y + S(6), r.Width - S(14), S(2)), S(1), e);
            FillR(Brand.Accent, new RectangleF(r.X + S(7), y + S(6), (r.Width - S(14)) * (0.35f + 0.25f * i), S(2)), S(1), e);
        }
    }

    private void Radio(Pal p, string id, int value, string title, string desc, RectangleF r, float e)
    {
        float h = H(id);
        float on = Math.Max(0, 1 - Math.Abs(_visT.Value - value));
        FillR(Ui.Mix(p.Card, p.Hover, h * 0.5f), r, S(12), e);
        StrokeR(Ui.Mix(Ui.Mix(p.Line, p.Sub, h * 0.6f), p.Accent, on), RectangleF.Inflate(r, -0.5f, -0.5f), S(12), 1 + S(1) * on, e);
        var c = new RectangleF(r.X + S(16), r.Y + (r.Height - S(20)) / 2, S(20), S(20));
        using (var pen = new Pen(F(Ui.Mix(p.Sub, p.Accent, on), e), Math.Max(1.4f, S(1.6f)))) _g.DrawEllipse(pen, c);
        if (on > 0.01f)
        {
            float d = S(10) * on;
            using var b = new SolidBrush(F(p.Accent, e));
            _g.FillEllipse(b, c.X + (c.Width - d) / 2, c.Y + (c.Height - d) / 2, d, d);
        }
        Txt(title, _fCard, p.Text, c.Right + S(12), r.Y + S(14), e);
        Txt(desc, _fCardSub, p.Sub, c.Right + S(12), r.Y + S(35), e, _fmtL, r.Right - c.Right - S(24));
        Hit(id, r, () =>
        {
            if (_vis == value) return;
            _vis = value;
            _visT.To(value, 300);
            St.Visibility = value;
            _app.Changed();
        });
    }

    // ---------- 5: son ----------

    private void DrawDone(Pal p)
    {
        Head(p, "SON", "Neredeyse bitti", "Son birkaç tercih. Hepsini sonra Ayarlar'dan değiştirebilirsin.");
        float rowH = S(62);
        var rows = new (string title, string desc)[]
        {
            ("Windows açılınca başlat", "Bilgisayar açılınca overlay kendiliğinden gelir"),
            ("Açılış animasyonu", "Uygulama açılırken logolu giriş ekranı"),
            ("Sıcaklık birimi", "Overlay'de ve pencerede"),
            ("Animasyonlar", "Pencere ve overlay geçişleri"),
        };
        for (int i = 0; i < rows.Length; i++)
        {
            float e = In(3 + i);
            var r = new RectangleF(L, ContentTop + i * (rowH + S(8)) + (1 - e) * S(12), R - L, rowH);
            FillR(p.Card, r, S(12), e);
            StrokeR(p.Line, RectangleF.Inflate(r, -0.5f, -0.5f), S(12), 1, e);
            Txt(rows[i].title, _fCard, p.Text, r.X + S(18), r.Y + S(14), e);
            Txt(rows[i].desc, _fCardSub, p.Sub, r.X + S(18), r.Y + S(35), e);
            switch (i)
            {
                case 0:
                    Toggle(p, "auto", new RectangleF(r.Right - S(62), r.Y + (rowH - S(24)) / 2, S(44), S(24)), _autoT, e, () =>
                    {
                        _autostart = !_autostart;
                        _autoT.To(_autostart ? 1 : 0, 200);
                    });
                    break;
                case 1:
                    Toggle(p, "splash", new RectangleF(r.Right - S(62), r.Y + (rowH - S(24)) / 2, S(44), S(24)), _splashT, e, () =>
                    {
                        _splash = !_splash;
                        _splashT.To(_splash ? 1 : 0, 200);
                        St.Splash = _splash;
                        _app.QueueSave();
                    });
                    break;
                case 2:
                    Seg(p, "unit", ["°C", "°F"], new RectangleF(r.Right - S(150), r.Y + (rowH - S(34)) / 2, S(132), S(34)), _unitT, e, v =>
                    {
                        _unit = v;
                        _unitT.To(v, 260);
                        St.Fahrenheit = v == 1;
                        _app.Changed();
                    });
                    break;
                default:
                    Seg(p, "anim", ["Kapalı", "Hızlı", "Normal"], new RectangleF(r.Right - S(268), r.Y + (rowH - S(34)) / 2, S(250), S(34)), _animT, e, v =>
                    {
                        _anim = v;
                        _animT.To(v, 260);
                        St.AnimSpeed = v;
                        _app.Changed();
                    });
                    break;
            }
        }
    }

    private void Toggle(Pal p, string id, RectangleF r, Tween pos, float e, Action flip)
    {
        float t = pos.Value, h = H(id);
        float rad = r.Height / 2;
        var off = Ui.Mix(p.Field, p.Hover, h);
        FillR(Ui.Mix(off, p.Accent, t), r, rad, e);
        if (t < 0.99f) StrokeR(Color.FromArgb((int)(200 * (1 - t)), p.Sub), RectangleF.Inflate(r, -0.5f, -0.5f), rad, 1, e);
        float d = S(14) + S(2) * h;
        float x0 = r.X + S(5), x1 = r.Right - S(5) - d;
        using var kb = new SolidBrush(F(Ui.Mix(p.Sub, p.AccentText, t), e));
        _g.FillEllipse(kb, x0 + (x1 - x0) * t, r.Y + (r.Height - d) / 2, d, d);
        Hit(id, RectangleF.Inflate(r, S(6), S(6)), flip);
    }

    // ================= gezinme =================

    private void Go(int next)
    {
        if (next < 0 || next > Final || next == _step || _trans.Running) return;
        if (_step == Final) return;
        _prev = _step;
        _dir = Math.Sign(next - _step);
        _step = next;
        _stepStart = Motion.NowMs + 70;
        _hoverId = null;
        _trans.Snap(0);
        _trans.To(1, 480);
        _enter.Snap(0);
        _enter.To(1, 1300);
        _dot.To(Math.Min(next, Steps - 1), 420);
        if (next == LookStep && Width > 0)
        {
            // önizlemeleri geçiş başlamadan hazırla (geçiş sırasında takılmasın)
            const int cols = 3;
            float gap = S(14), cw = (R - L - gap * (cols - 1)) / cols, ch = S(136);
            EnsureThumbs(new Size((int)(cw - S(16)), (int)(ch - S(46))));
        }
        Invalidate();
    }

    private void Next()
    {
        if (_step == DoneStep) Finish();
        else Go(_step + 1);
    }

    private void Back() => Go(_step - 1);

    private void Skip()
    {
        St.SetupDone = true;
        _app.QueueSave();
        _form.CloseSmooth();
    }

    private void Finish()
    {
        if (_autostart != _app.AutostartOn) _app.SetAutostart(_autostart);
        St.Splash = _splash;
        St.SetupDone = true;
        _app.Changed();
        if (!Motion.Enabled) { _form.CloseSmooth(); return; }
        Go(Final);
        _closeTimer.Snap(0);
        _closeTimer.To(1, 2100, _form.CloseSmooth);
    }

    // ---------- son: her şey hazır ----------

    private void DrawFinal(Pal p)
    {
        float cx = Width / 2f, cy = S(214);
        float d = S(92);
        var c = new RectangleF(cx - d / 2, cy - d / 2, d, d);
        float ring = Motion.EaseInOut(Clamp01(Since(80) / 620f));
        float fillA = Motion.EaseOut(Clamp01(Since(520) / 300f));
        float check = Motion.EaseOutQuint(Clamp01(Since(640) / 420f));
        float pop = Spring(Since(520) / 520f, 1.6f);

        // halka çizilerek kapanır, içi dolar, onay işareti çizilir
        if (fillA > 0)
        {
            float s = d * (0.86f + 0.14f * pop);
            using var fb = new SolidBrush(F(p.Accent, fillA));
            _g.FillEllipse(fb, cx - s / 2, cy - s / 2, s, s);
        }
        if (ring > 0 && fillA < 1)
        {
            float pw = Math.Max(1.6f, S(2.2f));
            using var pen = new Pen(F(p.Accent, 1 - fillA), pw) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            _g.DrawArc(pen, c, -90, 360 * ring);
        }
        if (check > 0)
        {
            PointF p0 = new(cx - d * 0.2f, cy + d * 0.02f), p1 = new(cx - d * 0.05f, cy + d * 0.17f), p2 = new(cx + d * 0.22f, cy - d * 0.14f);
            float l1 = Dist(p0, p1), l2 = Dist(p1, p2), len = (l1 + l2) * check;
            using var pen = new Pen(F(p.AccentText), Math.Max(2.6f, S(3.6f))) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            if (len <= l1) _g.DrawLine(pen, p0, Lerp(p0, p1, len / l1));
            else _g.DrawLines(pen, [p0, p1, Lerp(p1, p2, (len - l1) / l2)]);
        }

        float e1 = In(8), e2 = In(9);
        Txt("Her şey hazır", _fHero, p.Text, 0, S(290) + (1 - e1) * S(12), e1, _fmtC, Width);
        Txt("Overlay ekranın köşesinde. Bu pencereye tepsideki simgeden her zaman ulaşabilirsin.", _fSub, p.Sub, 0,
            S(336) + (1 - e2) * S(10), e2, _fmtC, Width);
    }

    public void Key(Keys k)
    {
        if (_step == Final) return;
        if (k == Keys.Enter) Next();
        else if (k == Keys.Right && _step < DoneStep) Go(_step + 1);
        else if (k == Keys.Left || (k == Keys.Back && _step > 0)) Back();
    }

    // ================= fare =================

    private (string id, RectangleF r, Action click)? HitAt(Point pt)
    {
        for (int i = _hits.Count - 1; i >= 0; i--)
            if (_hits[i].r.Contains(pt)) return _hits[i];
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        string? id = HitAt(e.Location)?.id;
        if (id != _hoverId)
        {
            if (_hoverId != null) HovT(_hoverId).To(0, 200);
            _hoverId = id;
            if (id != null) HovT(id).To(1, 130);
            Cursor = id != null ? Cursors.Hand : Cursors.Default;
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hoverId != null) HovT(_hoverId).To(0, 200);
        _hoverId = _pressId = null;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        if (e.Button == MouseButtons.Left) { _pressId = HitAt(e.Location)?.id; Invalidate(); }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var hit = HitAt(e.Location);
        string? pressed = _pressId;
        _pressId = null;
        Invalidate();
        if (e.Button == MouseButtons.Left && hit is { } h && h.id == pressed) h.click();
        base.OnMouseUp(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Wallpaper.Ready -= OnWallpaper;
            foreach (var b in _thumbs) b?.Dispose();
            _fmtL.Dispose(); _fmtC.Dispose(); _fmtR.Dispose(); _fmtWrap.Dispose();
        }
        base.Dispose(disposing);
    }
}
