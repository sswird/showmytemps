using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ShowMyTemps.UI;

internal delegate void WndProcFn(ref Message m);

/// Windows'un başlık çubuğu yerine uygulamanın kendi üst şeridi.
/// Pencere çerçevesi (gölge, yuvarlak köşeler, kenardan boyutlandırma, sürükleyip ekrana yapıştırma,
/// çift tıkla büyütme) korunur; sadece başlık kısmı kaldırılır ve üst şerit onun işini görür.
internal static class Chrome
{
    public const int WM_NCCALCSIZE = 0x0083, WM_NCHITTEST = 0x0084;
    public const int HTTRANSPARENT = -1, HTCLIENT = 1, HTCAPTION = 2, HTBORDER = 18;
    public const int HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);

    public enum Glyph { Minimize, Maximize, Restore, Close }

    /// Pencere oluşunca çerçeveyi yeniden hesaplat (başlık hemen kalksın).
    public static void Init(Form f) =>
        Native.SetWindowPos(f.Handle, IntPtr.Zero, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);

    private static int FrameY(Form f)
    {
        try { return GetSystemMetricsForDpi(33, (uint)f.DeviceDpi) + GetSystemMetricsForDpi(92, (uint)f.DeviceDpi); }
        catch { return 8; }
    }

    public static Point ScreenPoint(IntPtr lParam)
    {
        long v = lParam.ToInt64();
        return new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
    }

    /// Formun WndProc'unda çağrılır; mesajı işlediyse true döner.
    /// captionHeight: üst şeridin yüksekliği (boş yerleri pencereyi taşır).
    public static bool Handle(Form f, ref Message m, WndProcFn baseProc, int captionHeight, bool resizable)
    {
        if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
        {
            // varsayılan hesap kenarlıkları bırakır, başlığı keser; üst kenarı geri alıp başlığı tamamen kaldırıyoruz
            var before = Marshal.PtrToStructure<Native.RECT>(m.LParam);
            baseProc(ref m);
            var after = Marshal.PtrToStructure<Native.RECT>(m.LParam);
            after.Top = before.Top + (IsZoomed(f.Handle) ? FrameY(f) : 0);
            Marshal.StructureToPtr(after, m.LParam, false);
            m.Result = IntPtr.Zero;
            return true;
        }
        if (m.Msg == WM_NCHITTEST)
        {
            baseProc(ref m);
            int r = (int)m.Result;
            if (!resizable && r is >= HTLEFT and <= HTBOTTOMRIGHT)
            {
                m.Result = HTBORDER;
                return true;
            }
            if (r == HTCLIENT)
            {
                var pt = f.PointToClient(ScreenPoint(m.LParam));
                int band = Ui.S(f, 5);
                if (resizable && !IsZoomed(f.Handle) && pt.Y < band)
                    m.Result = pt.X < Ui.S(f, 14) ? HTTOPLEFT : pt.X >= f.ClientSize.Width - Ui.S(f, 14) ? HTTOPRIGHT : HTTOP;
                else if (pt.Y < captionHeight)
                    m.Result = HTCAPTION;
            }
            return true;
        }
        return false;
    }

    /// Pencere düğmesi: yuvarlak zemin (üstüne gelince), ince çizgili simge. Kapat düğmesi kırmızıya döner.
    public static void DrawButton(Graphics g, Glyph glyph, RectangleF cell, float hover, bool pressed, float k, Color fg, Color hoverBg)
    {
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool close = glyph == Glyph.Close;
        var pill = new RectangleF(cell.X + (cell.Width - 36 * k) / 2, cell.Y + (cell.Height - 30 * k) / 2, 36 * k, 30 * k);
        if (hover > 0.01f || pressed)
        {
            var bg = close ? Color.FromArgb(232, 64, 70) : hoverBg;
            if (pressed) bg = Ui.Mix(bg, Color.Black, 0.18f);
            using var p = Ui.Round(pill, 7 * k);
            using var b = new SolidBrush(Color.FromArgb((int)(255 * Math.Max(hover, pressed ? 1 : 0)), bg));
            g.FillPath(b, p);
        }
        var color = close ? Ui.Mix(fg, Color.White, hover) : fg;
        float s = 10 * k, cx = cell.X + cell.Width / 2, cy = cell.Y + cell.Height / 2;
        using var pen = new Pen(color, Math.Max(1f, 1.15f * k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (glyph)
        {
            case Glyph.Minimize:
                g.DrawLine(pen, cx - s / 2, cy, cx + s / 2, cy);
                break;
            case Glyph.Maximize:
                using (var p = Renderer.Rounded(new RectangleF(cx - s / 2, cy - s / 2, s, s), 2 * k)) g.DrawPath(pen, p);
                break;
            case Glyph.Restore:
            {
                float o = 2.2f * k, w = s - o;
                using (var p = Renderer.Rounded(new RectangleF(cx - s / 2, cy - s / 2 + o, w, w), 1.6f * k)) g.DrawPath(pen, p);
                // arkadaki kare: sadece görünen iki kenarı
                g.DrawLines(pen, [new PointF(cx - s / 2 + o, cy - s / 2 + o - 0.5f), new PointF(cx - s / 2 + o, cy - s / 2 + 1.6f * k),
                    new PointF(cx - s / 2 + o + 1.6f * k, cy - s / 2), new PointF(cx + s / 2 - 1.6f * k, cy - s / 2),
                    new PointF(cx + s / 2, cy - s / 2 + 1.6f * k), new PointF(cx + s / 2, cy + s / 2 - o - 1.6f * k),
                    new PointF(cx + s / 2 - 1.6f * k, cy + s / 2 - o), new PointF(cx + s / 2 - o + 0.5f, cy + s / 2 - o)]);
                break;
            }
            default:
                float c = s * 0.48f;
                g.DrawLine(pen, cx - c, cy - c, cx + c, cy + c);
                g.DrawLine(pen, cx - c, cy + c, cx + c, cy - c);
                break;
        }
        g.SmoothingMode = old;
    }
}
