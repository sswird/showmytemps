using System.Drawing.Drawing2D;
using System.Globalization;
using Microsoft.Win32;

namespace ShowMyTemps.UI;

internal static class Ui
{
    private static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);

    // pencere tonu (ApplyLook ile değişir)
    public static Color Bg { get; private set; } = C(21, 20, 19);
    public static Color Side { get; private set; } = C(17, 16, 15);
    public static Color Card { get; private set; } = C(30, 29, 27);
    public static Color Line { get; private set; } = C(44, 42, 40);
    public static Color Field { get; private set; } = C(41, 39, 37);
    public static Color FieldHover { get; private set; } = C(50, 48, 45);
    public static Color Raised { get; private set; } = C(64, 61, 57);
    public static Color Text { get; private set; } = C(238, 235, 230);
    public static Color Sub { get; private set; } = C(158, 154, 148);
    public static Color Faint { get; private set; } = C(108, 105, 100);
    public static bool IsLight { get; private set; }
    public static Color On => Text;
    public static Color OnText => Bg;

    public static Color Accent { get; private set; } = C(155, 108, 255);
    /// Vurgu renginin üstündeki yazı/işaret: açık vurguda koyu, koyu vurguda beyaz.
    public static Color AccentText { get; private set; } = C(255, 255, 255);

    public static readonly Color Warm = C(240, 180, 70);
    public static readonly Color Hot = C(240, 92, 80);
    public static readonly Color Danger = C(240, 104, 92);

    /// Arayüz boyutu (1 = %100) ve köşe yuvarlaklığı çarpanı. Pencere yeniden kurulunca uygulanır.
    public static float Scale { get; set; } = 1f;
    public static float Roundness { get; set; } = 1f;

    public sealed record Tone(string Id, string Name, Color Bg, Color Side, Color Card, Color Line,
        Color Field, Color FieldHover, Color Raised, Color Text, Color Sub, Color Faint, bool Light = false);

    public static readonly Tone[] Tones =
    [
        new("sicak", "Koyu", C(21, 20, 19), C(17, 16, 15), C(30, 29, 27), C(44, 42, 40),
            C(41, 39, 37), C(50, 48, 45), C(64, 61, 57), C(238, 235, 230), C(158, 154, 148), C(108, 105, 100)),
        new("grafit", "Gri", C(26, 26, 27), C(21, 21, 22), C(35, 35, 37), C(49, 49, 52),
            C(46, 46, 49), C(55, 55, 58), C(68, 68, 72), C(236, 236, 238), C(158, 158, 163), C(108, 108, 113)),
        new("gece", "Gece", C(15, 19, 27), C(11, 14, 21), C(23, 28, 39), C(36, 43, 57),
            C(33, 39, 52), C(41, 48, 63), C(53, 61, 78), C(230, 236, 245), C(146, 158, 178), C(98, 110, 130)),
        new("komur", "Siyah", C(0, 0, 0), C(0, 0, 0), C(17, 17, 17), C(36, 36, 36),
            C(30, 30, 30), C(40, 40, 40), C(54, 54, 54), C(240, 240, 240), C(150, 150, 150), C(100, 100, 100)),
        new("murdum", "Mor", C(23, 18, 26), C(18, 14, 21), C(33, 26, 37), C(49, 41, 55),
            C(46, 38, 51), C(56, 47, 62), C(70, 60, 77), C(240, 232, 244), C(164, 150, 170), C(114, 100, 120)),
        new("acik", "Açık", C(242, 241, 238), C(234, 232, 228), C(255, 255, 255), C(222, 219, 214),
            C(234, 232, 228), C(225, 222, 217), C(255, 255, 255), C(30, 29, 27), C(104, 100, 95), C(150, 146, 140), true),
    ];

    /// Vurgu rengi seçenekleri. "sistem" Windows'un vurgu rengini okur; "#RRGGBB" özel renk.
    public static readonly (string Id, string Name, Color? Color)[] Accents =
    [
        ("mor", "Mor", C(155, 108, 255)),
        ("sistem", "Windows", null),
        ("kehribar", "Kehribar", C(240, 180, 84)),
        ("kirmizi", "Kırmızı", C(240, 104, 92)),
        ("yesil", "Yeşil", C(104, 200, 128)),
        ("turkuaz", "Turkuaz", C(86, 200, 196)),
        ("mavi", "Mavi", C(100, 168, 245)),
        ("pembe", "Pembe", C(236, 140, 186)),
    ];

    public static Color AccentColor(string? id)
    {
        if (id != null && id.StartsWith('#') && Theme.FromHex(id) is Color custom) return custom;
        int i = Array.FindIndex(Accents, a => a.Id == id);
        return i < 0 ? Accents[0].Color!.Value : Accents[i].Color ?? SystemAccent();
    }

    public static void ApplyLook(string? tone, string? accent)
    {
        var t = Tones.FirstOrDefault(x => x.Id == tone) ?? Tones[0];
        Bg = t.Bg; Side = t.Side; Card = t.Card; Line = t.Line;
        Field = t.Field; FieldHover = t.FieldHover; Raised = t.Raised;
        Text = t.Text; Sub = t.Sub; Faint = t.Faint; IsLight = t.Light;
        var a = AccentColor(accent);
        // açık tonda çok açık vurgular okunmaz; biraz koyulaştır
        if (IsLight && a.GetBrightness() > 0.62f) a = Mix(a, Color.Black, 0.18f);
        Accent = a;
        AccentText = Luma(a) > 0.55f ? C(24, 20, 14) : C(255, 255, 255);
    }

    private static float Luma(Color c) => (0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B) / 255f;

    /// Windows'un vurgu paletinden koyu temada kullanılan açık tonu okur (Ayarlar uygulamasının kullandığı ton).
    private static Color SystemAccent()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent");
            if (key?.GetValue("AccentPalette") is byte[] p && p.Length >= 8)
            {
                var c = C(p[4], p[5], p[6]); // palet[1] = "Light 2"
                return c.GetBrightness() < 0.35f ? Mix(c, Color.White, 0.35f) : c;
            }
        }
        catch { }
        return C(96, 205, 255);
    }

    // Türkçe sayı biçimi: 4,85 GHz · %38
    public static readonly NumberFormatInfo Tr = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    private static readonly Dictionary<(float, int), Font> Cache = [];

    // Ana yazı tipi Google Sans (uygulamaya gömülü). Yüklenemezse Segoe UI.
    private static readonly string TextFamily = Pick("Google Sans", "Segoe UI Variable Text", "Segoe UI");
    private static readonly string TextSemi = Pick("Google Sans SemiBold", "Segoe UI Variable Text Semibold", "Segoe UI Semibold");

    private static string Pick(params string[] families)
    {
        foreach (var f in families)
        {
            try { if (Fonts.Exists(f)) return f; }
            catch { }
        }
        return families[^1];
    }

    public static Font Font(float pt, bool semibold = false)
    {
        int kind = semibold ? 1 : 0;
        float size = MathF.Round(pt * Scale * 4) / 4;
        if (!Cache.TryGetValue((size, kind), out var f))
        {
            f = Fonts.Create(semibold ? TextSemi : TextFamily, size, FontStyle.Regular, GraphicsUnit.Point);
            Cache[(size, kind)] = f;
        }
        return f;
    }

    public static Font Title(float pt) => Font(pt, true);

    private static readonly Dictionary<Font, (int CapTop, int Baseline, int Box)> InkCache = [];
    private const TextFormatFlags LineFlags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

    /// Yazının GDI kutusu içindeki gerçek yeri: büyük harfin üstü, taban çizgisi ve kutu yüksekliği.
    /// Google Sans'ta GDI'ın satır kutusu harflerin neredeyse üç katı; çok satırlı yazı buna göre sıkı dizilir.
    public static (int CapTop, int Baseline, int Box) Ink(Font f)
    {
        if (InkCache.TryGetValue(f, out var m)) return m;
        int box = TextRenderer.MeasureText("Ag", f).Height;
        int w = Math.Max(8, box), top = -1, bottom = -1;
        using (var bmp = new Bitmap(w, box + 2))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                TextRenderer.DrawText(g, "H", f, new Point(1, 0), Color.Black, Color.White, TextFormatFlags.NoPadding);
            }
            for (int y = 0; y < bmp.Height; y++)
                for (int x = 0; x < w; x++)
                    if (bmp.GetPixel(x, y).R < 128) { if (top < 0) top = y; bottom = y; break; }
        }
        if (top < 0) { top = box / 4; bottom = box * 3 / 4; }
        m = (top, bottom + 1, box);
        InkCache[f] = m;
        return m;
    }

    /// Çok satırlı yazıda iki satır arası (büyük harf yüksekliğinin ~2 katı, okunaklı ve sıkı).
    public static int LinePitch(Font f)
    {
        var k = Ink(f);
        return Math.Max(1, (int)MathF.Round((k.Baseline - k.CapTop) * 2.05f));
    }

    /// Kelimelerden satırlara böler; satırları DrawWrapped çizer.
    public static List<string> Wrap(string text, Font f, int width)
    {
        var lines = new List<string>();
        var big = new Size(int.MaxValue, int.MaxValue);
        foreach (var para in text.Split('\n'))
        {
            string cur = "";
            foreach (var word in para.Split(' '))
            {
                string trial = cur.Length == 0 ? word : cur + " " + word;
                if (cur.Length > 0 && TextRenderer.MeasureText(trial, f, big, LineFlags).Width > width)
                {
                    lines.Add(cur);
                    cur = word;
                }
                else cur = trial;
            }
            lines.Add(cur);
        }
        return lines;
    }

    public static int WrappedHeight(int lineCount, Font f) =>
        lineCount <= 0 ? 0 : (lineCount - 1) * LinePitch(f) + Ink(f).Box;

    public static void DrawWrapped(Graphics g, List<string> lines, Font f, Color c, int x, int y, int width)
    {
        int pitch = LinePitch(f), box = Ink(f).Box;
        foreach (var line in lines)
        {
            TextRenderer.DrawText(g, line, f, new Rectangle(x, y, width, box), c, LineFlags | TextFormatFlags.EndEllipsis);
            y += pitch;
        }
    }

    public static int S(Control c, float v) => (int)Math.Round(v * c.DeviceDpi / 96f * Scale);

    public static GraphicsPath Round(RectangleF r, float rad) => Renderer.Rounded(r, rad * Roundness);

    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    /// Büyük harfli küçük başlıklar için harf aralıklı yazı.
    public static float DrawSpaced(Graphics g, string text, Font f, Color c, int x, int y, float spacing)
    {
        const TextFormatFlags fl = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.NoClipping;
        float cx = x;
        foreach (char ch in Lang.L(text))
        {
            string s = ch.ToString();
            TextRenderer.DrawText(g, s, f, new Point((int)MathF.Round(cx), y), c, fl);
            cx += TextRenderer.MeasureText(g, s, f, new Size(int.MaxValue, int.MaxValue), fl).Width + spacing;
        }
        return cx - spacing;
    }
}

internal static class DarkMenu
{
    public static readonly ToolStripRenderer Renderer = new DarkRenderer();

    public static ContextMenuStrip Create() => new()
    {
        Renderer = Renderer,
        ShowImageMargin = false,
        ShowCheckMargin = true,
        Font = Ui.Font(9f),
    };

    public static ToolStripMenuItem Sub(ToolStrip owner, string text) => new(text)
    {
        DropDown = new ToolStripDropDownMenu
        {
            Renderer = Renderer,
            ShowImageMargin = false,
            ShowCheckMargin = true,
            Font = owner.Font,
        },
    };

    private sealed class Colors : ProfessionalColorTable
    {
        private static Color Bg => Ui.Card;
        private static Color Hover => Ui.FieldHover;
        private static Color Ln => Ui.Line;

        public override Color ToolStripDropDownBackground => Bg;
        public override Color ImageMarginGradientBegin => Bg;
        public override Color ImageMarginGradientMiddle => Bg;
        public override Color ImageMarginGradientEnd => Bg;
        public override Color MenuBorder => Ln;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuItemPressedGradientBegin => Hover;
        public override Color MenuItemPressedGradientMiddle => Hover;
        public override Color MenuItemPressedGradientEnd => Hover;
        public override Color SeparatorDark => Ln;
        public override Color SeparatorLight => Bg;
        public override Color CheckBackground => Bg;
        public override Color CheckSelectedBackground => Hover;
        public override Color CheckPressedBackground => Hover;
    }

    private sealed class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new Colors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            bool isShortcut = e.Item is ToolStripMenuItem mi && mi.ShortcutKeyDisplayString == e.Text;
            e.TextColor = !e.Item.Enabled || isShortcut ? Ui.Sub : Ui.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Ui.Sub;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            if (r.Width <= 0 || r.Height <= 0) r = new Rectangle(4, (e.Item.Height - 16) / 2, 16, 16);
            var g = e.Graphics;
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(Ui.Text, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen,
            [
                new PointF(r.Left + r.Width * 0.26f, r.Top + r.Height * 0.52f),
                new PointF(r.Left + r.Width * 0.43f, r.Top + r.Height * 0.68f),
                new PointF(r.Left + r.Width * 0.76f, r.Top + r.Height * 0.34f),
            ]);
            g.SmoothingMode = old;
        }
    }
}
