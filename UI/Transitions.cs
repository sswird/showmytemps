namespace ShowMyTemps.UI;

/// Bir kontrolün o anki görüntüsü. GDI bitmap'te tutulur; geçiş sırasında AlphaBlend ile
/// her karede ucuzca basılır (GDI+ ile saydam çizmekten kat kat hızlı).
internal sealed class Shot : IDisposable
{
    private IntPtr _dc, _bmp, _old;
    public int Width { get; }
    public int Height { get; }

    public Shot(Control c)
    {
        Width = Math.Max(1, c.Width);
        Height = Math.Max(1, c.Height);
        IntPtr screen = Native.GetDC(IntPtr.Zero);
        try
        {
            _dc = Native.CreateCompatibleDC(screen);
            _bmp = Native.CreateCompatibleBitmap(screen, Width, Height);
        }
        finally { Native.ReleaseDC(IntPtr.Zero, screen); }
        _old = Native.SelectObject(_dc, _bmp);
        Native.SendMessage(c.Handle, Native.WM_PRINT, _dc,
            (IntPtr)(Native.PRF_CLIENT | Native.PRF_CHILDREN | Native.PRF_ERASEBKGND | Native.PRF_NONCLIENT));
    }

    public void Draw(IntPtr hdc, int x, int y, float alpha)
    {
        if (_dc == IntPtr.Zero) return;
        int a = (int)MathF.Round(Math.Clamp(alpha, 0, 1) * 255);
        if (a <= 0) return;
        if (a >= 255) Native.BitBlt(hdc, x, y, Width, Height, _dc, 0, 0, Native.SRCCOPY);
        else Native.AlphaBlend(hdc, x, y, Width, Height, _dc, 0, 0, Width, Height,
            new Native.BLENDFUNCTION { SourceConstantAlpha = (byte)a });
    }

    /// Görüntünün bir şeridini çizer (kaynak dışına taşan kısım kırpılır).
    public void DrawPart(IntPtr hdc, int dx, int dy, int sx, int sy, int w, int h, float alpha)
    {
        if (_dc == IntPtr.Zero) return;
        if (sy < 0) { dy -= sy; h += sy; sy = 0; }
        if (sx < 0) { dx -= sx; w += sx; sx = 0; }
        w = Math.Min(w, Width - sx);
        h = Math.Min(h, Height - sy);
        if (w <= 0 || h <= 0) return;
        int a = (int)MathF.Round(Math.Clamp(alpha, 0, 1) * 255);
        if (a <= 0) return;
        if (a >= 255) Native.BitBlt(hdc, dx, dy, w, h, _dc, sx, sy, Native.SRCCOPY);
        else Native.AlphaBlend(hdc, dx, dy, w, h, _dc, sx, sy, w, h, new Native.BLENDFUNCTION { SourceConstantAlpha = (byte)a });
    }

    public void Dispose()
    {
        if (_dc == IntPtr.Zero) return;
        Native.SelectObject(_dc, _old);
        Native.DeleteObject(_bmp);
        Native.DeleteDC(_dc);
        _dc = IntPtr.Zero;
    }
}

/// Sekme değişirken üste binen ince katman: eski sayfa hızla solar, yenisi geldiği yönden
/// kayarak belirir. Gerçek sayfa bu sırada altta hazırdır; geçiş bitince katman kaybolur.
internal sealed class PageTransition : Control
{
    private const int Duration = 240;
    private Shot? _from, _to;
    private int _dir;
    private readonly Tween _t;

    public PageTransition()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        SetStyle(ControlStyles.Selectable, false);
        _t = new Tween(1, Invalidate, x => x);
        Visible = false;
    }

    public bool Running => _to != null;

    /// dir: +1 sağdaki sekmeye, -1 soldakine gidiliyor.
    public void Play(Shot? from, Shot to, int dir)
    {
        _t.Snap(0); // önceki geçiş yarım kaldıysa onu bitirir (eski görüntüler serbest kalır)
        Stop();
        _from = from;
        _to = to;
        _dir = dir;
        Bounds = Parent!.ClientRectangle;
        Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
        Visible = true;
        BringToFront();
        _t.To(1, Duration, Stop);
    }

    private void Stop()
    {
        _from?.Dispose();
        _to?.Dispose();
        _from = _to = null;
        if (Visible) Visible = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Bg);
        if (_to == null) return;
        float t = _t.Value;
        // eski sayfa hızla solar; yenisi az bir kaymayla, yumuşak kalkıp yavaşlayarak gelir
        float outA = 1 - Motion.EaseOut(Math.Clamp(t / 0.35f, 0, 1));
        float inT = Motion.Standard(Math.Clamp((t - 0.08f) / 0.92f, 0, 1));
        float shift = Ui.S(this, 14);
        IntPtr hdc = g.GetHdc();
        try
        {
            _from?.Draw(hdc, (int)MathF.Round(-_dir * shift * 0.35f * (1 - outA)), 0, outA);
            _to.Draw(hdc, (int)MathF.Round(_dir * shift * (1 - inT)), 0, inT);
        }
        finally { g.ReleaseHdc(hdc); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _from?.Dispose();
            _to?.Dispose();
            _from = _to = null;
        }
        base.Dispose(disposing);
    }
}


/// Sayfa içindeki yükseklik değişimlerini yumuşatan katman. Değişiklikten önce ve sonra sayfanın
/// görüntüsü alınır; katman bu iki görüntü arasında akar. Gerçek kontroller bu sırada zaten yerindedir,
/// her karede tek bir pencere boyanır, onlarca satır yeniden yerleşmez (takılma olmaz).
internal sealed class RevealLayer : Control
{
    private Shot? _a, _b;
    private int _top, _h0, _h1, _srcX;
    private bool _fade;
    private readonly Tween _t;

    public RevealLayer()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        SetStyle(ControlStyles.Selectable, false);
        _t = new Tween(1, Invalidate, x => x);
        Visible = false;
    }

    /// Bölüm açılıp kapanırken: top'tan itibaren oldH yüksekliğindeki alan newH olur, alttakiler kayar.
    public void Reveal(Rectangle bounds, Shot before, Shot after, int srcX, int top, int oldH, int newH)
    {
        Begin(bounds, before, after);
        _fade = false;
        _srcX = srcX;
        _top = top; _h0 = oldH; _h1 = newH;
        int ms = Math.Clamp(200 + Math.Abs(newH - oldH) / 4, 220, 340);
        _t.To(1, ms, Stop);
    }

    /// Satır görünüp kaybolduğunda: eski ve yeni görünüm arasında yumuşak geçiş.
    public void Crossfade(Rectangle bounds, Shot before, Shot after)
    {
        Begin(bounds, before, after);
        _fade = true;
        _top = 0;
        _srcX = 0;
        _t.To(1, 170, Stop);
    }

    private void Begin(Rectangle bounds, Shot before, Shot after)
    {
        _t.Snap(0);
        Stop();
        _a = before;
        _b = after;
        Bounds = bounds;
        Visible = true;
        BringToFront();
    }

    private void Stop()
    {
        _a?.Dispose();
        _b?.Dispose();
        _a = _b = null;
        if (Visible) Visible = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Bg);
        if (_a == null || _b == null) return;
        float t = _t.Value;
        IntPtr hdc = g.GetHdc();
        try
        {
            if (_fade)
            {
                _a.DrawPart(hdc, 0, 0, 0, _top, Width, Height, 1);
                _b.DrawPart(hdc, 0, 0, 0, _top, Width, Height, Motion.EaseOut(t));
                return;
            }
            float e2 = Motion.Standard(t);
            int h = (int)MathF.Round(_h0 + (_h1 - _h0) * e2);
            bool opening = _h1 > _h0;
            // değişen bölge: açılırken yeni görüntüden, kapanırken eskisinden; hafif saydamlıkla
            var area = opening ? _b : _a;
            float alpha = opening ? Math.Clamp(t * 1.6f, 0, 1) : 1 - Math.Clamp(t * 1.3f, 0, 1);
            area.DrawPart(hdc, 0, 0, _srcX, _top, Width, h, alpha);
            // alttakiler: değişen bölgenin hemen altından, onunla birlikte kayar
            var below = opening ? _a : _b;
            int src = _top + (opening ? _h0 : _h1);
            below.DrawPart(hdc, 0, h, _srcX, src, Width, Height - h, 1);
        }
        finally { g.ReleaseHdc(hdc); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _a?.Dispose();
            _b?.Dispose();
            _a = _b = null;
        }
        base.Dispose(disposing);
    }
}
