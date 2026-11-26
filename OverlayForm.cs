using ShowMyTemps.UI;
using System.Runtime.InteropServices;
using static ShowMyTemps.Native;

namespace ShowMyTemps;

internal sealed class OverlayForm : Form
{
    private const int HkToggle = 1, HkLock = 2, HkLayout = 3;

    private readonly App _app;
    private readonly Renderer _renderer = new();
    private readonly Surface _surface = new();
    private readonly System.Windows.Forms.Timer _zTimer = new() { Interval = 1000 };
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private Snapshot _from = new(), _target = new(), _shownSnap = new();
    private long _animStart, _lastFrame;
    private int _animMs = 1, _zTick;
    private bool _animating;           // FrameClock'a abone mi
    private readonly Action _frameHandler;
    private bool _autoHidden; // "sadece tam ekran uygulamalarda" kuralı yüzünden gizli
    private bool _shown = true;
    private readonly Tween _fade, _swap;
    private bool _swapping;          // düzen değişiyor: eski görüntü sönerken yeniden çizilmez
    private Tween? _move;            // köşeye kayarak gitme
    private Point _moveFrom, _moveTo;
    private byte Alpha => (byte)Math.Clamp((int)Math.Round(_fade.Value * _swap.Value * _hover.Value * St.Opacity * 2.55f), 0, 255);
    private readonly Tween _hover;
    private readonly System.Windows.Forms.Timer _hoverTimer = new() { Interval = 120 };
    private bool _gameFg; // tam ekran bir uygulama önde mi (saniyede bir bakılır)

    public bool IsShown => _shown;
    private Settings St => _app.St;

    public OverlayForm(App app)
    {
        _app = app;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        MaximizeBox = false;
        MinimizeBox = false;
        ControlBox = false;
        AutoScaleMode = AutoScaleMode.None;
        Text = "ShowMyTemps Overlay";
        TopMost = true;
        Location = InitialLocation(app.St);
        Size = new Size(1, 1);

        _hover = new Tween(1, PresentOnly);
        _zTimer.Tick += (_, _) =>
        {
            _gameFg = GameInForeground();
            CheckVisibility();
            bool wantHover = St.HoverFade && _app.ClickThrough && _shown;
            if (wantHover != _hoverTimer.Enabled) { _hoverTimer.Enabled = wantHover; if (!wantHover) _hover.To(1, 200); }
            if (++_zTick % 3 == 0) KeepOnTop();
        };
        _frameHandler = AnimTick;
        _fade = new Tween(0, PresentOnly);
        _swap = new Tween(1, PresentOnly);
        _hoverTimer.Tick += (_, _) => CheckHover();
    }

    /// Yeniden çizmeden sadece saydamlığı günceller (fade karelerinde ucuz).
    private void PresentOnly()
    {
        if (!IsHandleCreated || IsDisposed) return;
        GetWindowRect(Handle, out var r);
        _surface.Present(Handle, new Point(r.Left, r.Top), Alpha);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
            if (_app?.ClickThrough == true) cp.ExStyle |= WS_EX_TRANSPARENT;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _app.RegisterHotkeys();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Redraw();
        _fade.To(1, 320);
        _zTimer.Start();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _zTimer.Stop();
        SavePosition();
        UnregisterHotKey(Handle, HkToggle);
        UnregisterHotKey(Handle, HkLock);
        UnregisterHotKey(Handle, HkLayout);
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _zTimer.Dispose();
            _hoverTimer.Dispose();
            StopAnim();
            _surface.Dispose();
            _renderer.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        Redraw();
    }

    // ================= çizim =================

    /// Yeni okuma: değerler eskiden yeniye kısa bir animasyonla kayar, sonra çizim tamamen durur.
    public void OnData()
    {
        _target = _app.Last;
        if (!_shown || _autoHidden)
        {
            _shownSnap = _target;
            return; // görünmüyorken hiç çizme
        }
        // oyun öndeyken (isteğe bağlı) hiç animasyon yok: tek çizim, sonra hiçbir şey
        bool calm = St.GameCalm && _gameFg;
        if (!St.OverlayAnim || !_shownSnap.Ready || calm)
        {
            _shownSnap = _target;
            Redraw();
            if (St.HotPulse && _renderer.HasHot && !calm) StartPulse();
            return;
        }
        _from = _shownSnap;
        _animStart = _clock.ElapsedMilliseconds;
        _animMs = Math.Clamp(St.IntervalMs / 2, 180, 450);
        _lastFrame = 0;
        StartAnim();
        AnimTick();
    }

    /// Fare overlay'in üstüne gelince (kilitliyken tıklamalar geçer) arkası görünsün diye soluklaşır.
    private void CheckHover()
    {
        if (!IsHandleCreated || !Visible) return;
        GetWindowRect(Handle, out var r);
        var c = Cursor.Position;
        bool over = c.X >= r.Left && c.X < r.Right && c.Y >= r.Top && c.Y < r.Bottom;
        float target = over ? 0.22f : 1f;
        if (Math.Abs(_hover.Target - target) > 0.01f) _hover.To(target, over ? 160 : 260);
    }

    private void StartPulse()
    {
        _animStart = _clock.ElapsedMilliseconds - _animMs;
        StartAnim();
    }

    // kareler ekran yenilemesinden gelir (FrameClock); değer akışı en fazla ~60, nabız ~30 kare/sn.
    // Oyunun kare hızına dokunmamak için üst sınır var, ama her kare tam ekran taramasına denk gelir.
    private void StartAnim()
    {
        if (_animating) return;
        _animating = true;
        FrameClock.Add(_frameHandler);
    }

    private void StopAnim()
    {
        if (!_animating) return;
        _animating = false;
        FrameClock.Remove(_frameHandler);
    }

    private void AnimTick()
    {
        if (!_shown || _autoHidden || IsDisposed)
        {
            StopAnim();
            return;
        }
        long now = _clock.ElapsedMilliseconds;
        float t = Math.Clamp((now - _animStart) / (float)_animMs, 0, 1);
        int minGap = t < 1 ? 13 : 30;
        if (t < 1 && now - _lastFrame < minGap) return;
        if (t >= 1 && _lastFrame > 0 && now - _lastFrame < minGap && _shownSnap == _target) return;
        _lastFrame = now;
        // quint ease-out: hızlı başlar, hedefe süzülerek yaklaşır
        float u = 1 - t;
        float eased = 1 - u * u * u * u * u;
        _shownSnap = t >= 1 ? _target : Snapshot.Lerp(_from, _target, eased);
        Redraw();
        bool pulsing = St.HotPulse && _renderer.HasHot && !(St.GameCalm && _gameFg);
        if (t >= 1 && !pulsing) StopAnim();
    }

    /// Düzen/tema değişimi: eski görüntü 0,1 sn'de söner, yenisi çizilip belirir.
    public void Swap()
    {
        if (!IsHandleCreated || IsDisposed || !_shown || _autoHidden || !Visible || !Motion.Enabled) return;
        _swapping = true;
        _swap.To(0, 110, () =>
        {
            _swapping = false;
            if (IsDisposed) return;
            Redraw();
            _swap.To(1, 190);
        });
    }

    public void Redraw()
    {
        if (!IsHandleCreated || IsDisposed || _swapping) return;
        float k = DeviceDpi / 96f * St.Scale / 100f;
        _renderer.Pulse = St.HotPulse ? 0.5f + 0.5f * MathF.Sin(_clock.ElapsedMilliseconds / 1100f * MathF.PI * 2) : 0;
        _renderer.Configure(k, St);
        _renderer.History = _app.History;

        var snap = _shownSnap.Ready ? _shownSnap : _app.Last;
        var size = _renderer.Measure(snap);
        var g = _surface.Begin(size);
        _renderer.Draw(g, snap, size, !_app.ClickThrough);
        _surface.Present(Handle, AnchoredPosition(size), Alpha);
    }

    /// Panel sağ/alt kenara yapışıksa, boyutu değişince o kenarda kalsın.
    private Point AnchoredPosition(Size newSize)
    {
        GetWindowRect(Handle, out var r);
        int x = r.Left, y = r.Top;
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        if (w > 1 && h > 1)
        {
            var scr = Screen.FromHandle(Handle).Bounds;
            int m = EdgePad;
            if (Math.Abs(r.Right - (scr.Right - m)) <= 2 || Math.Abs(r.Right - scr.Right) <= 1)
                x = r.Right - newSize.Width;
            if (Math.Abs(r.Bottom - (scr.Bottom - m)) <= 2 || Math.Abs(r.Bottom - scr.Bottom) <= 1)
                y = r.Bottom - newSize.Height;
        }
        return new Point(x, y);
    }

    private int EdgeMargin => (int)Math.Round(St.EdgeMargin * DeviceDpi / 96f);

    /// Ekran kenarına bırakılan pay; panel gölgesi zaten pay bıraktığı için ondan düşülür.
    private int EdgePad => Math.Max(0, EdgeMargin - _renderer.ShadowMargin);

    /// "Sadece tam ekran uygulamalarda" seçiliyse, ön planda tam ekran bir pencere yokken overlay'i gizler.
    /// Ayar penceresi açıkken her zaman görünür (konumlandırabilmek için).
    private void CheckVisibility()
    {
        bool want = St.Visibility == 0 || _app.MoveMode || GameInForeground();
        if (want != _autoHidden) return;
        _autoHidden = !want;
        if (!_shown) return;
        if (_autoHidden) _fade.To(0, 220, () => { if (_autoHidden && !IsDisposed) Hide(); });
        else
        {
            _fade.Snap(0);
            _shownSnap = _app.Last;
            Show();
            Redraw();
            KeepOnTop();
            _fade.To(1, 220);
        }
    }

    private bool GameInForeground()
    {
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == Handle) return false;
        GetWindowThreadProcessId(fg, out uint pid);
        if (pid == Environment.ProcessId) return false;
        var cls = new System.Text.StringBuilder(64);
        GetClassName(fg, cls, cls.Capacity);
        if (cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;
        if (!GetWindowRect(fg, out var r)) return false;
        var scr = Screen.FromHandle(fg).Bounds;
        return r.Left <= scr.Left && r.Top <= scr.Top && r.Right >= scr.Right && r.Bottom >= scr.Bottom;
    }

    private void KeepOnTop()
    {
        // pencereli tam ekran oyunlar bazen z-sırasını ele geçirir; sessizce geri al
        if (_shown && !_app.Tray.MenuOpen)
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
    }

    // ================= komutlar =================

    public void SetShown(bool on)
    {
        _shown = on;
        if (on && _autoHidden) return; // kural gereği gizli; uygun olunca kendisi görünür
        if (on)
        {
            _fade.Snap(0);
            _shownSnap = _app.Last;
            Show();
            Redraw();
            KeepOnTop();
            _fade.To(1, 200);
        }
        else _fade.To(0, 180, () => { if (!_shown && !IsDisposed) Hide(); });
    }

    public void ApplyLock()
    {
        long ex = GetWindowLongPtr(Handle, GWL_EXSTYLE).ToInt64();
        ex = _app.ClickThrough ? ex | WS_EX_TRANSPARENT : ex & ~(long)WS_EX_TRANSPARENT;
        SetWindowLongPtr(Handle, GWL_EXSTYLE, new IntPtr(ex));
    }

    public bool[] RegisterHotkeys()
    {
        var ok = new bool[3];
        if (!IsHandleCreated) return [true, true, true];
        int[] ids = [HkToggle, HkLock, HkLayout];
        int[] keys = [St.HkToggle, St.HkLock, St.HkLayout];
        for (int i = 0; i < 3; i++)
        {
            UnregisterHotKey(Handle, ids[i]);
            if (keys[i] == 0) { ok[i] = true; continue; }
            var k = (Keys)keys[i];
            uint mods = MOD_NOREPEAT;
            if (k.HasFlag(Keys.Control)) mods |= MOD_CONTROL;
            if (k.HasFlag(Keys.Shift)) mods |= MOD_SHIFT;
            if (k.HasFlag(Keys.Alt)) mods |= MOD_ALT;
            ok[i] = RegisterHotKey(Handle, ids[i], mods, (uint)(k & Keys.KeyCode));
        }
        return ok;
    }

    /// 0 sol üst, 1 sağ üst, 2 sol alt, 3 sağ alt. screen null ise overlay'in bulunduğu ekran.
    /// Aynı ekranda kayarak gider; başka ekrana atlarken doğrudan yerine konur.
    public void MoveToCorner(int corner, Screen? screen = null)
    {
        var target = screen ?? Screen.FromHandle(Handle);
        var scr = target.Bounds;
        var size = _surface.Size;
        int m = EdgePad;
        int x = corner is 0 or 2 ? scr.Left + m : scr.Right - m - size.Width;
        int y = corner is 0 or 1 ? scr.Top + m : scr.Bottom - m - size.Height;
        GetWindowRect(Handle, out var r);
        _moveFrom = new Point(r.Left, r.Top);
        _moveTo = new Point(x, y);
        _move ??= new Tween(0, MoveStep, Motion.EaseInOut);
        _move.Snap(0);
        bool sameScreen = Screen.FromHandle(Handle).DeviceName == target.DeviceName;
        if (sameScreen && Visible) _move.To(1, 340, SavePosition);
        else _move.Snap(1);
        SavePosition();
    }

    private void MoveStep()
    {
        if (_move == null || !IsHandleCreated || IsDisposed) return;
        float t = _move.Value;
        int x = (int)Math.Round(_moveFrom.X + (_moveTo.X - _moveFrom.X) * t);
        int y = (int)Math.Round(_moveFrom.Y + (_moveTo.Y - _moveFrom.Y) * t);
        SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    public int ScreenIndex => Array.IndexOf(Screen.AllScreens, Screen.FromHandle(Handle));

    /// Overlay'in en yakın olduğu köşe (0 sol üst, 1 sağ üst, 2 sol alt, 3 sağ alt).
    public int CurrentCorner
    {
        get
        {
            if (!IsHandleCreated) return 0;
            GetWindowRect(Handle, out var r);
            var scr = Screen.FromHandle(Handle).Bounds;
            bool right = (r.Left + r.Right) / 2 > scr.Left + scr.Width / 2;
            bool bottom = (r.Top + r.Bottom) / 2 > scr.Top + scr.Height / 2;
            return (bottom ? 2 : 0) + (right ? 1 : 0);
        }
    }

    private void SavePosition()
    {
        if (!IsHandleCreated) return;
        GetWindowRect(Handle, out var r);
        St.X = r.Left;
        St.Y = r.Top;
        _app.QueueSave();
    }

    private static Point InitialLocation(Settings st)
    {
        if (st.X != int.MinValue)
        {
            var probe = new Point(st.X + 20, st.Y + 10);
            if (Screen.AllScreens.Any(s => s.Bounds.Contains(probe))) return new Point(st.X, st.Y);
        }
        var b = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        return new Point(b.Left + 16, b.Top + 16);
    }

    // ================= pencere mesajları =================

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WM_NCHITTEST:
                if (!_app.ClickThrough)
                {
                    m.Result = HTCAPTION; // her yerden sürüklenebilir
                    return;
                }
                break;

            case WM_MOUSEACTIVATE:
                m.Result = MA_NOACTIVATE; // oyundan odağı asla çalma
                return;

            case WM_NCLBUTTONDBLCLK:
                _app.ShowMain();
                return;

            case WM_NCRBUTTONUP:
            case WM_CONTEXTMENU:
                _app.Tray.ShowAt(Cursor.Position);
                return;

            case WM_MOVING:
                SnapToEdges(m.LParam);
                m.Result = 1;
                return;

            case WM_EXITSIZEMOVE:
                SavePosition();
                break;

            case WM_HOTKEY:
                switch ((int)m.WParam)
                {
                    case HkToggle: _app.ToggleOverlay(); break;
                    case HkLock: _app.ToggleLock(); break;
                    case HkLayout: _app.ToggleLayout(); break;
                }
                return;
        }
        base.WndProc(ref m);
    }

    private void SnapToEdges(IntPtr lParam)
    {
        var r = Marshal.PtrToStructure<RECT>(lParam);
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        var scr = Screen.FromRectangle(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)).Bounds;
        int m = EdgePad;
        int d = (int)Math.Round(14 * DeviceDpi / 96f);
        int x = r.Left, y = r.Top;

        if (Math.Abs(x - (scr.Left + m)) < d) x = scr.Left + m;
        else if (Math.Abs(x + w - (scr.Right - m)) < d) x = scr.Right - m - w;
        if (Math.Abs(y - (scr.Top + m)) < d) y = scr.Top + m;
        else if (Math.Abs(y + h - (scr.Bottom - m)) < d) y = scr.Bottom - m - h;

        r.Left = x; r.Top = y; r.Right = x + w; r.Bottom = y + h;
        Marshal.StructureToPtr(r, lParam, false);
    }
}
