using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using static ShowMyTemps.Native;

namespace ShowMyTemps.UI;

/// Açılış ekranı (~4 sn): logo gösterisi.
/// Kart belirir; logonun çerçevesi bir kalemle çizilir gibi oluşur, içi dolar, çubuklar tek tek
/// yükselir. Logo sola kayarken yazı harf harf aşağıdan yükselir, alt yazı tek tek yazılır.
/// Altta ince bir ilerleme çizgisi ve durum yazısı; bitince çubuklar küçük bir sekme yapar.
/// Kareler ekran yenilemesiyle (FrameClock) çizilir; değişmeyen zemin bir kez hazırlanıp saklanır.
/// Tıklayınca beklemeden kapanır.
internal sealed class SplashForm : Form
{
    private const float MainSec = 4.1f, OutSec = 0.45f;
    private const float CardW = 520, CardH = 310, Pad = 46;
    private const float LogoBig = 88, LogoSmall = 60, Gap = 18, CenterY = 126;
    private const string Word = "ShowMyTemps";
    private string Tagline = "DONANIM İZLEYİCİ";

    private static readonly Color Light = Brand.Light, Amber = Brand.Accent;
    private static readonly Color Sub = Color.FromArgb(150, 146, 140), Faint = Color.FromArgb(104, 100, 95);

    private readonly App _app;
    private readonly Surface _surface = new();
    private readonly Stopwatch _clock = new();
    private readonly Action _frame;
    private readonly string _version;
    private float _k = 1, _skipAt = -1, _doneAt = -1;
    private bool _done;
    private string? _found;
    private Font? _word, _tag, _status;
    private Bitmap? _base;
    private float _wordW, _ascent;
    private float[] _letterX = [], _tagX = [];
    private float _tagW;
    private string _shownStatus = "", _prevStatus = "";
    private float _statusAt = -10;

    public event Action? Finished;

    public SplashForm(App app)
    {
        _app = app;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        Text = "ShowMyTemps";
        Size = new Size(1, 1);
        var v = typeof(App).Assembly.GetName().Version;
        _version = v == null ? "" : $"{v.Major}.{v.Minor}";
        _frame = Frame;
        _app.SnapshotArrived += OnSnapshot;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
            return cp;
        }
    }

    private Size FullSize => new((int)Math.Ceiling((CardW + Pad * 2) * _k), (int)Math.Ceiling((CardH + Pad * 2) * _k));

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        InitResources(DeviceDpi / 96f);
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        var size = FullSize;
        Location = new Point(wa.X + (wa.Width - size.Width) / 2, wa.Y + (wa.Height - size.Height) / 2 - (int)(20 * _k));
        _clock.Start();
        Frame();
        FrameClock.Add(_frame);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (_skipAt < 0) _skipAt = Math.Min((float)_clock.Elapsed.TotalSeconds, MainSec);
        base.OnMouseDown(e);
    }

    private void OnSnapshot()
    {
        var s = _app.Last;
        if (_found != null || !s.Ready) return;
        var parts = new[] { s.CpuName, s.GpuName }.Where(p => p.Length > 0).ToArray();
        if (parts.Length > 0) _found = string.Join("  ·  ", parts);
    }

    private float End => _skipAt >= 0 ? Math.Min(MainSec, _skipAt + 0.35f) : MainSec;

    private void Frame()
    {
        if (_done || IsDisposed) return;
        float t = (float)_clock.Elapsed.TotalSeconds;
        float end = End;
        if (t >= end + OutSec)
        {
            Finish();
            return;
        }
        var g = _surface.Begin(FullSize);
        float alpha = DrawFrame(g, t, end);
        _surface.Present(Handle, Location, (byte)(255 * alpha));
    }

    private void Finish()
    {
        if (_done) return;
        _done = true;
        FrameClock.Remove(_frame);
        _app.SnapshotArrived -= OnSnapshot;
        Finished?.Invoke();
        Close();
    }

    // ================= hazırlık: değişmeyen parçalar bir kez çizilir =================

    private void InitResources(float k)
    {
        _k = k;
        Tagline = Lang.L("DONANIM İZLEYİCİ");
        _word = Fonts.Make("Google Sans", true, 34 * k);
        _tag = Fonts.Make("Google Sans", true, 10 * k);
        _status = Fonts.Make("Google Sans", false, 11.5f * k);

        using (var mb = new Bitmap(1, 1))
        using (var mg = Graphics.FromImage(mb))
        using (var fmt = Typo())
        {
            mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            // harfler tek tek yükseldiği için her birinin yeri önceden ölçülür
            _letterX = new float[Word.Length];
            for (int i = 0; i < Word.Length; i++)
                _letterX[i] = i == 0 ? 0 : mg.MeasureString(Word[..i], _word, PointF.Empty, fmt).Width;
            _wordW = mg.MeasureString(Word, _word, PointF.Empty, fmt).Width;
            float sp = 2.4f * k, x = 0;
            _tagX = new float[Tagline.Length];
            for (int i = 0; i < Tagline.Length; i++)
            {
                _tagX[i] = x;
                x += mg.MeasureString(Tagline[i].ToString(), _tag, PointF.Empty, fmt).Width + sp;
            }
            _tagW = x - sp;
        }
        var ff = _word.FontFamily;
        _ascent = _word.Size * ff.GetCellAscent(_word.Style) / ff.GetEmHeight(_word.Style);

        var size = FullSize;
        _base = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(_base);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var card = CardRect;
        float rad = 22 * k;

        // yumuşak, aşağı düşen gölge
        for (int i = 12; i >= 1; i--)
        {
            float grow = i * 3.2f * k;
            var sr = new RectangleF(card.X - grow, card.Y - grow * 0.5f + 12 * k, card.Width + grow * 2, card.Height + grow * 1.6f);
            using var sp = Renderer.Rounded(sr, rad + grow);
            using var sb = new SolidBrush(Color.FromArgb(9, 0, 0, 0));
            g.FillPath(sb, sp);
        }

        using var path = Renderer.Rounded(card, rad);
        using (var fill = new LinearGradientBrush(RectangleF.Inflate(card, 0, 1),
                   Color.FromArgb(26, 25, 24), Color.FromArgb(15, 14, 14), 90f))
            g.FillPath(fill, path);

        var saved = g.Save();
        g.SetClip(path);
        // ince film dokusu: düz renk yerine basılı bir yüzey hissi
        using (var grain = Grain(size.Width, size.Height))
            g.DrawImageUnscaled(grain, 0, 0);
        // kenarlara doğru belli belirsiz kararma
        using (var vp = new GraphicsPath())
        {
            vp.AddEllipse(RectangleF.Inflate(card, card.Width * 0.18f, card.Height * 0.32f));
            using var vb = new PathGradientBrush(vp)
            {
                CenterColor = Color.FromArgb(0, 0, 0, 0),
                SurroundColors = [Color.FromArgb(64, 0, 0, 0)],
                FocusScales = new PointF(0.55f, 0.45f),
            };
            g.FillPath(vb, vp);
        }
        using (var hl = new Pen(Color.FromArgb(18, 255, 255, 255), Math.Max(1f, k)))
            g.DrawLine(hl, card.X + rad, card.Y + 1, card.Right - rad, card.Y + 1);
        g.Restore(saved);
        using (var border = new Pen(Color.FromArgb(24, 255, 255, 255))) g.DrawPath(border, path);
    }

    private static StringFormat Typo()
    {
        var f = (StringFormat)StringFormat.GenericTypographic.Clone();
        f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
        return f;
    }

    /// Rastgele açık/koyu noktalardan oluşan çok hafif doku (sabit tohum: her açılışta aynı).
    private static Bitmap Grain(int w, int h)
    {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        var px = new int[w * h];
        var rnd = new Random(1234);
        for (int i = 0; i < px.Length; i++)
        {
            int v = rnd.Next(256);
            if (v < 118) { int a = (118 - v) * 10 / 118; px[i] = a << 24; }
            else if (v > 150) { int a = (v - 150) * 7 / 105; px[i] = a << 24 | a << 16 | a << 8 | a; }
        }
        Marshal.Copy(px, 0, data.Scan0, px.Length);
        bmp.UnlockBits(data);
        return bmp;
    }

    private RectangleF CardRect => new(Pad * _k, Pad * _k, CardW * _k, CardH * _k);

    // ================= zamanlama =================

    private static float Clamp01(float x) => Math.Clamp(x, 0, 1);
    private static float EaseOut(float x) => 1 - MathF.Pow(1 - Clamp01(x), 3);
    private static float EaseOutQuint(float x) => 1 - MathF.Pow(1 - Clamp01(x), 5);
    private static float EaseIn(float x) => MathF.Pow(Clamp01(x), 2);
    private static float Smooth(float x) { x = Clamp01(x); return x * x * (3 - 2 * x); }

    private static float EaseInOut(float x)
    {
        x = Clamp01(x);
        return x < 0.5f ? 4 * x * x * x : 1 - MathF.Pow(-2 * x + 2, 3) / 2;
    }

    /// Yay: hedefi biraz aşıp geri oturur.
    private static float Spring(float x, float c = 1.7f)
    {
        x = Clamp01(x);
        float c3 = c + 1;
        return 1 + c3 * MathF.Pow(x - 1, 3) + c * MathF.Pow(x - 1, 2);
    }

    // gerçek bir yükleme gibi: hızlanıp yavaşlayan, arada kısa duraklayan ilerleme
    private static readonly (float t, float p)[] Keys =
        [(1.2f, 0f), (1.7f, 0.2f), (2.05f, 0.3f), (2.6f, 0.62f), (3.0f, 0.71f), (3.45f, 0.9f), (3.85f, 1f)];

    private float Progress(float t)
    {
        float p = 0;
        if (t >= Keys[^1].t) p = 1;
        else
            for (int i = 1; i < Keys.Length; i++)
                if (t < Keys[i].t)
                {
                    var (t0, p0) = Keys[i - 1];
                    var (t1, p1) = Keys[i];
                    p = t < t0 ? 0 : p0 + (p1 - p0) * Smooth((t - t0) / (t1 - t0));
                    break;
                }
        if (_skipAt >= 0) p = Math.Max(p, EaseOut((t - _skipAt) / 0.3f));
        return Clamp01(p);
    }

    private static Color A(Color c, float a) => Color.FromArgb((int)Math.Clamp(c.A * a, 0, 255), c);

    // ================= çizim =================

    /// Bir kareyi çizer; pencerenin o anki toplam saydamlığını döndürür.
    private float DrawFrame(Graphics g, float t, float end)
    {
        float k = _k;
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.Bilinear;

        float intro = EaseOutQuint(t / 0.75f);
        float outro = t > end ? EaseIn((t - end) / OutSec) : 0;
        float scale = 0.95f + 0.05f * intro + 0.03f * outro;
        float scaleY = 0.86f + 0.14f * intro + 0.03f * outro;
        var size = FullSize;
        var state = g.Save();
        if (Math.Abs(scale - 1) > 0.0005f || Math.Abs(scaleY - 1) > 0.0005f)
        {
            g.TranslateTransform(size.Width / 2f, size.Height / 2f);
            g.ScaleTransform(scale, scaleY);
            g.TranslateTransform(-size.Width / 2f, -size.Height / 2f);
            g.DrawImage(_base!, 0, 0, size.Width, size.Height);
        }
        else g.DrawImage(_base!, new Rectangle(0, 0, size.Width, size.Height), 0, 0, size.Width, size.Height, GraphicsUnit.Pixel);

        var card = CardRect;
        float p = Progress(t);
        if (p >= 1 && _doneAt < 0) _doneAt = t;

        // kompozisyon: logo ortadan sola kayar, yazı sağında yükselir
        float compW = (LogoSmall + Gap) * k + _wordW;
        float left = card.X + (card.Width - compW) / 2;
        float cy = card.Y + CenterY * k;
        float slide = EaseInOut((t - 1.45f) / 0.68f);
        float centerX = card.X + card.Width / 2;
        float cx = centerX + (left + LogoSmall * k / 2 - centerX) * slide;
        float logo = (LogoBig + (LogoSmall - LogoBig) * slide) * k;

        // çıkışta içerik kartla birlikte sönmeden önce hafifçe yukarı kayar
        if (outro > 0) g.TranslateTransform(0, -outro * 14 * k);
        DrawLogo(g, cx, cy, logo, t);
        DrawWord(g, left + (LogoSmall + Gap) * k, cy, cx + logo / 2 + 2 * k, t);
        DrawProgress(g, card, t, p);

        g.Restore(state);
        return Clamp01(EaseOut(t / 0.35f) * (1 - outro));
    }

    private void DrawLogo(Graphics g, float cx, float cy, float size, float t)
    {
        float k = _k;
        float appear = EaseOut((t - 0.15f) / 0.3f);
        if (appear <= 0) return;
        float pop = Spring((t - 0.15f) / 0.7f, 1.1f);
        float s = size * (0.8f + 0.2f * pop);
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        var box = new RectangleF(-s / 2, -s / 2, s, s);
        float rr = s * 0.24f;
        using var path = Renderer.Rounded(box, rr);

        // içi, çerçeve çizildikten sonra dolar
        float fill = EaseOut((t - 0.72f) / 0.4f);
        if (fill > 0)
            using (var b = new SolidBrush(A(Brand.Box, fill))) g.FillPath(b, path);

        // çerçeve: bir kalemle çiziliyormuş gibi soldan başlayıp döner, sonra sakin bir kenara dönüşür
        float trace = EaseInOut((t - 0.2f) / 0.75f);
        if (trace > 0)
        {
            float pw = Math.Max(1.2f, 1.6f * k);
            float perim = 4 * (s - 2 * rr) + MathF.Tau * rr;
            var color = Color.FromArgb((int)(appear * (200 - 166 * fill)), 236, 233, 228);
            using var pen = new Pen(color, pw) { DashCap = DashCap.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            if (trace < 0.999f)
            {
                float drawn = Math.Max(0.01f, perim * trace / pw);
                pen.DashPattern = [drawn, perim / pw + 2];
            }
            g.DrawPath(pen, path);
        }

        // çubuklar: tek tek yaylanarak yükselir, yerleşince hafifçe nefes alır, bitişte küçük bir sekme
        float[] grow = new float[3];
        float breathe = Smooth((t - 2.3f) / 0.6f);
        for (int i = 0; i < 3; i++)
        {
            grow[i] = Spring((t - (0.88f + i * 0.1f)) / 0.52f);
            grow[i] *= 1 + 0.04f * breathe * MathF.Sin(MathF.Tau * (t * 0.8f + i * 0.31f));
            if (_doneAt >= 0)
            {
                float u = (t - _doneAt - i * 0.07f) / 0.42f;
                if (u is > 0 and < 1) grow[i] *= 1 - 0.22f * MathF.Sin(MathF.PI * u);
            }
        }
        Brand.DrawMark(g, box, appear, grow, box: false);
        g.Restore(st);
    }

    private void DrawWord(Graphics g, float x, float cy, float clipLeft, float t)
    {
        float k = _k;
        float baseline = cy + 0.36f * _word!.Size;
        float top = baseline - _ascent;
        float rise = _word.Size * 0.8f;
        using var fmt = Typo();

        var st = g.Save();
        // harfler logonun sağında, taban çizgisinin altından yükselerek belirir
        g.SetClip(RectangleF.FromLTRB(clipLeft, top - 6 * k, CardRect.Right, baseline + _word.Size * 0.3f));
        for (int i = 0; i < Word.Length; i++)
        {
            float e = EaseOutQuint((t - (1.62f + i * 0.034f)) / 0.55f);
            if (e <= 0) continue;
            using var b = new SolidBrush(A(i >= 6 ? Amber : Light, e));
            g.DrawString(Word[i].ToString(), _word, b, x + _letterX[i], top + (1 - e) * rise, fmt);
        }

        // bitince yazının üstünden geçen ince bir parıltı (sadece harflerin üstünde)
        if (_doneAt >= 0)
        {
            float u = (t - _doneAt - 0.1f) / 0.75f;
            if (u is > 0 and < 1)
            {
                float band = 60 * k;
                float bx = x - band + (_wordW + band * 2) * EaseInOut(u);
                using var lg = new LinearGradientBrush(new RectangleF(bx - band / 2, top, band, _word.Size * 1.4f),
                    Color.Transparent, Color.Transparent, 0f)
                {
                    InterpolationColors = new ColorBlend
                    {
                        Colors = [Color.FromArgb(0, 255, 252, 246), Color.FromArgb(105, 255, 252, 246), Color.FromArgb(0, 255, 252, 246)],
                        Positions = [0f, 0.5f, 1f],
                    },
                    WrapMode = WrapMode.TileFlipX,
                };
                g.SetClip(new RectangleF(bx - band / 2, top - 6 * k, band, _word.Size * 1.6f));
                g.DrawString(Word, _word, lg, x, top, fmt);
            }
        }
        g.Restore(st);

        // alt yazı: harf harf yazılır, sonra sürüm belirir
        float ty = baseline + 14 * k;
        for (int i = 0; i < Tagline.Length; i++)
        {
            float e = EaseOut((t - (2.25f + i * 0.024f)) / 0.18f);
            if (e <= 0) break;
            using var tb = new SolidBrush(A(Sub, e));
            g.DrawString(Tagline[i].ToString(), _tag!, tb, x + 1 * k + _tagX[i], ty + (1 - e) * 3 * k, fmt);
        }
        float va = EaseOut((t - 2.75f) / 0.35f);
        if (va > 0)
            using (var vb = new SolidBrush(A(Faint, va)))
                g.DrawString(_version, _tag!, vb, x + 1 * k + _tagW + 10 * k, ty, fmt);
    }

    private void DrawProgress(Graphics g, RectangleF card, float t, float p)
    {
        float k = _k;
        float appear = EaseOut((t - 1.1f) / 0.5f);
        if (appear <= 0) return;
        float x0 = card.X + 64 * k, x1 = card.Right - 64 * k, y = card.Y + 234 * k, h = 2 * k;

        using (var tr = Renderer.Rounded(new RectangleF(x0, y, x1 - x0, h), h / 2))
        using (var tb = new SolidBrush(A(Color.FromArgb(24, 255, 255, 255), appear)))
            g.FillPath(tb, tr);
        float w = (x1 - x0) * p;
        if (w > 0.5f)
        {
            using var fr = Renderer.Rounded(new RectangleF(x0, y, Math.Max(w, h), h), h / 2);
            using var fb = new LinearGradientBrush(new RectangleF(x0, y, Math.Max(1, x1 - x0), h),
                A(Color.FromArgb(255, 96, 64, 190), appear), A(Amber, appear), 0f);
            g.FillPath(fb, fr);
            // ucunda küçük, net bir nokta
            float d = 2.4f * k;
            using var hb = new SolidBrush(A(Color.FromArgb(255, 255, 240, 214), appear));
            g.FillEllipse(hb, x0 + w - d, y + h / 2 - d, d * 2, d * 2);
        }

        string status = p < 0.08f ? "Başlatılıyor"
            : p < 0.3f ? "Sensörler aranıyor"
            : p < 0.6f ? (_found ?? "Donanım tanınıyor")
            : p < 0.8f ? "Ayarlar yükleniyor"
            : p < 0.999f ? "Overlay hazırlanıyor"
            : "Hazır";
        if (status != _shownStatus)
        {
            _prevStatus = _shownStatus;
            _shownStatus = status;
            _statusAt = t;
        }
        using var fmt = Typo();
        fmt.Trimming = StringTrimming.EllipsisCharacter;
        float ty = y + 14 * k;
        float sw = EaseOutQuint((t - _statusAt) / 0.35f);
        float sd = 11 * k;
        var sr = new RectangleF(x0, ty + 1.5f * k, sd, sd);
        using (var sp = new Pen(A(Amber, appear), Math.Max(1.4f, 1.6f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            if (_doneAt < 0) g.DrawArc(sp, sr, t * 400 % 360, 250);
            else
            {
                float c = EaseOutQuint((t - _doneAt) / 0.35f);
                using (var rp = new Pen(A(Color.FromArgb(70, Amber), appear * c), sp.Width)) g.DrawEllipse(rp, sr);
                PointF a0 = new(sr.X + sd * 0.25f, sr.Y + sd * 0.52f), a1 = new(sr.X + sd * 0.43f, sr.Y + sd * 0.7f), a2 = new(sr.X + sd * 0.76f, sr.Y + sd * 0.32f);
                if (c > 0.05f) g.DrawLines(sp, [a0, a1, new PointF(a1.X + (a2.X - a1.X) * c, a1.Y + (a2.Y - a1.Y) * c)]);
            }
        }
        float shift = sd + 8 * k;
        var box = new RectangleF(x0 + shift, ty, x1 - x0 - 60 * k - shift, 20 * k);
        if (sw < 1 && _prevStatus.Length > 0)
            using (var b = new SolidBrush(A(Sub, appear * (1 - sw))))
                g.DrawString(Lang.L(_prevStatus), _status!, b, new RectangleF(box.X, box.Y - sw * 6 * k, box.Width, box.Height), fmt);
        using (var b = new SolidBrush(A(status == "Hazır" ? Light : Sub, appear * sw)))
            g.DrawString(Lang.L(status), _status!, b, new RectangleF(box.X, box.Y + (1 - sw) * 6 * k, box.Width, box.Height), fmt);

        using var rf = Typo();
        rf.Alignment = StringAlignment.Far;
        using (var b = new SolidBrush(A(p >= 1 ? Amber : Faint, appear)))
            g.DrawString(Lang.Pct((int)MathF.Round(p * 100)), _status!, b, new RectangleF(x0, ty, x1 - x0, 20 * k), rf);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            FrameClock.Remove(_frame);
            _surface.Dispose();
            _word?.Dispose();
            _tag?.Dispose();
            _status?.Dispose();
            _base?.Dispose();
            _app.SnapshotArrived -= OnSnapshot;
        }
        base.Dispose(disposing);
    }
}
