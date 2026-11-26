using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace ShowMyTemps.UI;

/// Masaüstü duvar kâğıdı: önizleme ve hazır tasarım kutularının zemini olarak kullanılır,
/// böylece overlay'in gerçek ekranda nasıl duracağı görünür. Arka planda bir kez yüklenir
/// ve küçültülmüş hâli saklanır; yüklenemezse (düz renk duvar kâğıdı gibi) null döner.
internal static class Wallpaper
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SystemParametersInfo(int action, int param, StringBuilder sb, int ini);

    private const int SPI_GETDESKWALLPAPER = 0x0073;

    private static Bitmap? _image;
    private static bool _started;

    /// Yükleme bitince (UI iş parçacığında) bir kez çağrılır.
    public static event Action? Ready;

    public static Bitmap? Image => _image;

    public static void Preload()
    {
        if (_started) return;
        _started = true;
        var ui = SynchronizationContext.Current;
        Task.Run(() =>
        {
            Bitmap? bmp = null;
            try
            {
                var sb = new StringBuilder(520);
                if (SystemParametersInfo(SPI_GETDESKWALLPAPER, sb.Capacity, sb, 0))
                {
                    string path = sb.ToString();
                    if (path.Length > 0 && File.Exists(path))
                    {
                        using var fs = File.OpenRead(path);
                        using var src = System.Drawing.Image.FromStream(fs);
                        // bellekte büyük resim tutmayalım: en fazla 1600 piksel genişlik
                        float sc = Math.Min(1f, 1600f / src.Width);
                        bmp = new Bitmap(Math.Max(1, (int)(src.Width * sc)), Math.Max(1, (int)(src.Height * sc)), PixelFormat.Format32bppPArgb);
                        using var g = Graphics.FromImage(bmp);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(src, 0, 0, bmp.Width, bmp.Height);
                    }
                }
            }
            catch
            {
                bmp?.Dispose();
                bmp = null;
            }
            void Done()
            {
                _image = bmp;
                if (bmp != null) Ready?.Invoke();
            }
            if (ui != null) ui.Post(_ => Done(), null);
            else Done();
        });
    }

    private static readonly Dictionary<int, Bitmap> SoftCache = [];
    private static Bitmap? _softSrc;

    /// Bulanık hâli: önce çok küçültülür (ayrıntı kaybolur, renk kalır), sonra yumuşakça büyütülür.
    /// detail küçüldükçe daha bulanık. Her ayrıntı düzeyi bir kez üretilip saklanır.
    private static Bitmap? SoftImage(int detail)
    {
        var img = _image;
        if (img == null) return null;
        if (_softSrc != img)
        {
            foreach (var b in SoftCache.Values) b.Dispose();
            SoftCache.Clear();
            _softSrc = img;
        }
        if (SoftCache.TryGetValue(detail, out var soft)) return soft;
        int tw = Math.Max(4, detail), th = Math.Max(2, img.Height * tw / img.Width);
        using var tiny = new Bitmap(tw, th, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(tiny))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(img, new Rectangle(0, 0, tw, th));
        }
        int sw = 360, sh = Math.Max(2, img.Height * sw / img.Width);
        soft = new Bitmap(sw, sh, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(soft))
        using (var ia = new ImageAttributes())
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            ia.SetWrapMode(WrapMode.TileFlipXY); // kenarlar kararmasın
            g.DrawImage(tiny, new Rectangle(0, 0, sw, sh), 0, 0, tw, th, GraphicsUnit.Pixel, ia);
        }
        SoftCache[detail] = soft;
        return soft;
    }

    /// Bulanık duvar kâğıdını alanı dolduracak şekilde çizer; üstüne koyuluk ve kenarlarda hafif gölge.
    public static bool DrawSoft(Graphics g, Rectangle r, int detail = 40, float dim = 0, float focusX = 0.5f, float focusY = 0.5f)
    {
        var img = SoftImage(detail);
        if (img == null || r.Width < 2 || r.Height < 2) return false;
        float sc = Math.Max(r.Width / (float)img.Width, r.Height / (float)img.Height);
        float sw = r.Width / sc, sh = r.Height / sc;
        float sx = Math.Clamp((img.Width - sw) * focusX, 0, Math.Max(0, img.Width - sw));
        float sy = Math.Clamp((img.Height - sh) * focusY, 0, Math.Max(0, img.Height - sh));
        var oldI = g.InterpolationMode;
        var oldP = g.PixelOffsetMode;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using (var ia = new ImageAttributes())
        {
            ia.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(img, r, sx, sy, sw, sh, GraphicsUnit.Pixel, ia);
        }
        g.InterpolationMode = oldI;
        g.PixelOffsetMode = oldP;
        if (dim > 0)
            using (var b = new SolidBrush(Color.FromArgb((int)(255 * Math.Clamp(dim, 0, 1)), 0, 0, 0))) g.FillRectangle(b, r);
        // kenarlarda hafif kararma: göz ortaya gelsin
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(r.X - r.Width * 0.25f, r.Y - r.Height * 0.3f, r.Width * 1.5f, r.Height * 1.6f);
            using var pg = new PathGradientBrush(path)
            {
                CenterColor = Color.FromArgb(0, 0, 0, 0),
                SurroundColors = [Color.FromArgb(70, 0, 0, 0)],
                FocusScales = new PointF(0.55f, 0.55f),
            };
            g.FillRectangle(pg, r);
        }
        return true;
    }

    /// Duvar kâğıdını verilen alanı dolduracak şekilde (kırparak) çizer.
    /// focusX/Y: resmin hangi bölgesinin görüneceği (0..1). dim: üstüne serilen koyuluk (0..1).
    public static bool DrawCover(Graphics g, Rectangle r, float focusX = 0.5f, float focusY = 0.5f, float dim = 0, float zoom = 1f)
    {
        var img = _image;
        if (img == null || r.Width < 2 || r.Height < 2) return false;
        float sc = Math.Max(r.Width / (float)img.Width, r.Height / (float)img.Height) * zoom;
        float sw = r.Width / sc, sh = r.Height / sc;
        float sx = Math.Clamp((img.Width - sw) * focusX, 0, Math.Max(0, img.Width - sw));
        float sy = Math.Clamp((img.Height - sh) * focusY, 0, Math.Max(0, img.Height - sh));
        var oldI = g.InterpolationMode;
        var oldP = g.PixelOffsetMode;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(img, r, sx, sy, sw, sh, GraphicsUnit.Pixel);
        g.InterpolationMode = oldI;
        g.PixelOffsetMode = oldP;
        if (dim > 0)
            using (var b = new SolidBrush(Color.FromArgb((int)(255 * Math.Clamp(dim, 0, 1)), 0, 0, 0))) g.FillRectangle(b, r);
        return true;
    }
}
