using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using static ShowMyTemps.Native;

namespace ShowMyTemps;

/// Katmanlı pencere için premultiplied ARGB tampon. GDI+ doğrudan DIB belleğine çizer,
/// UpdateLayeredWindow ile tek seferde ekrana basılır. Boyut değişmedikçe hiçbir şey yeniden ayrılmaz.
internal sealed class Surface : IDisposable
{
    private IntPtr _dc, _dib, _old;
    private Bitmap? _bmp;
    private Graphics? _g;
    private int _w, _h;

    public Size Size => new(_w, _h);

    public Graphics Begin(Size s)
    {
        int w = Math.Max(1, s.Width), h = Math.Max(1, s.Height);
        if (_g == null || w != _w || h != _h) Create(w, h);
        return _g!;
    }

    private void Create(int w, int h)
    {
        Free();
        var bi = new BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = w,
            biHeight = -h, // yukarıdan aşağı
            biPlanes = 1,
            biBitCount = 32,
        };
        IntPtr screen = GetDC(IntPtr.Zero);
        _dc = CreateCompatibleDC(screen);
        ReleaseDC(IntPtr.Zero, screen);
        _dib = CreateDIBSection(_dc, ref bi, 0, out IntPtr bits, IntPtr.Zero, 0);
        _old = SelectObject(_dc, _dib);
        _bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
        _g = Graphics.FromImage(_bmp);
        Renderer.Prepare(_g);
        _w = w;
        _h = h;
    }

    public void Present(IntPtr hwnd, Point pos, byte alpha = 255)
    {
        if (_g == null) return;
        _g.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
        var dst = new POINT { X = pos.X, Y = pos.Y };
        var src = new POINT();
        var size = new SIZE { Cx = _w, Cy = _h };
        var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = alpha, AlphaFormat = 1 };
        UpdateLayeredWindow(hwnd, IntPtr.Zero, ref dst, ref size, _dc, ref src, 0, ref blend, ULW_ALPHA);
    }

    private void Free()
    {
        _g?.Dispose();
        _g = null;
        _bmp?.Dispose();
        _bmp = null;
        if (_dc != IntPtr.Zero)
        {
            SelectObject(_dc, _old);
            DeleteObject(_dib);
            DeleteDC(_dc);
            _dc = _dib = _old = IntPtr.Zero;
        }
    }

    public void Dispose() => Free();
}
