using System.Drawing.Drawing2D;

namespace ShowMyTemps.UI;

/// Uygulamanın kendi işareti: koyu yuvarlak kare içinde üç çubuk, sonuncusu mor.
/// Simge, açılış ekranı ve pencere başlığı aynı çizimi kullanır.
internal static class Brand
{
    public static readonly Color Accent = Color.FromArgb(155, 108, 255);
    public static readonly Color Light = Color.FromArgb(236, 233, 228);
    public static readonly Color Box = Color.FromArgb(30, 30, 33);

    // çubukların kutu içindeki yerleri: (sol, sağ, üst); hepsi aynı tabana oturur
    private static readonly (float x0, float x1, float top)[] Bars =
        [(0.25f, 0.36f, 0.47f), (0.445f, 0.555f, 0.28f), (0.64f, 0.75f, 0.38f)];
    private const float Bottom = 0.76f;

    /// grow: her çubuğun 0..1 yüksekliği (animasyon için); null ise tam boy.
    public static void DrawMark(Graphics g, RectangleF r, float alpha = 1f, float[]? grow = null, bool box = true)
    {
        alpha = Math.Clamp(alpha, 0, 1);
        if (alpha <= 0) return;
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (box)
        {
            using var bp = Renderer.Rounded(r, r.Width * 0.24f);
            using (var bb = new SolidBrush(A(Box, alpha))) g.FillPath(bb, bp);
            using var pen = new Pen(Color.FromArgb((int)(34 * alpha), 255, 255, 255), Math.Max(1f, r.Width / 48f));
            g.DrawPath(pen, bp);
        }
        for (int i = 0; i < Bars.Length; i++)
        {
            float k = grow == null ? 1 : grow[i];
            if (k <= 0.001f) continue;
            var (x0, x1, top) = Bars[i];
            float h = (Bottom - top) * r.Height * k;
            var br = new RectangleF(r.X + x0 * r.Width, r.Y + Bottom * r.Height - h, (x1 - x0) * r.Width, h);
            using var bp = Renderer.Rounded(br, Math.Min(br.Width / 2, r.Width * 0.03f));
            using var bb = new SolidBrush(A(i == 2 ? Accent : Light, alpha));
            g.FillPath(bb, bp);
        }
        g.SmoothingMode = old;
    }

    private static Color A(Color c, float a) => Color.FromArgb((int)Math.Clamp(c.A * a, 0, 255), c);
}
