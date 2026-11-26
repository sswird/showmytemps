using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace ShowMyTemps.UI;

/// Overlay'in önizlemesi. Gerçek overlay ile aynı çizim kodu ve aynı ayarlar; sığmazsa doğrudan
/// küçük ölçekte çizilir (büyük çizip küçültmek hem bulanık hem yavaş olurdu).
/// Zemin seçilebilir: koyu, açık, damalı ya da kendi resmin (ör. bir oyun ekran görüntüsü).
internal sealed class PreviewPanel : Control
{
    private readonly App _app;
    private readonly Renderer _renderer = new();
    private readonly Segmented _backdrop;
    private Bitmap? _buf, _image, _wall;
    private Bitmap? _wallSrc;
    private Size _wallFor;
    private string _imagePath = "";
    private Size _imageFor;
    private Snapshot _from = new(), _to = new();
    private readonly Tween _lerp;

    public PreviewPanel(App app)
    {
        _app = app;
        // alt kontrol, yerleşimi tetikleyen Font/BackColor atamalarından önce oluşmalı
        _backdrop = new Segmented("Masaüstü", "Koyu", "Açık", "Resim");
        _backdrop.Picked += PickBackdrop;
        _backdrop.Font = Ui.Font(8.25f);
        _lerp = new Tween(1, LerpFrame, Motion.EaseOutQuint);

        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Ui.Side;
        Font = Ui.Font(9f);
        Controls.Add(_backdrop);

        _app.SnapshotArrived += OnData;
        _app.SettingsChanged += OnSettings;
        Wallpaper.Ready += Invalidate;
        Wallpaper.Preload();
        OnSettings();
    }

    private double _lastFrame;

    // overlay'i yeniden çizmek birkaç ms sürer: değer akışında saniyede ~60 kare yeter
    private void LerpFrame()
    {
        double now = Motion.NowMs;
        if (_lerp.Running && now - _lastFrame < 15) return;
        _lastFrame = now;
        Invalidate();
    }

    private void OnSettings()
    {
        _backdrop.SelectedIndex = _app.St.PreviewBg;
        Invalidate();
    }

    private void PickBackdrop(int i)
    {
        var st = _app.St;
        if (i == 3)
        {
            // resim: ilk seferde ya da tekrar tıklanınca dosya sor
            if (st.PreviewBg == 3 || !File.Exists(st.PreviewImage))
            {
                using var dlg = new OpenFileDialog
                {
                    Title = Lang.L("Önizleme için bir resim seç"),
                    Filter = Lang.L("Resimler|*.png;*.jpg;*.jpeg;*.bmp;*.webp|Tüm dosyalar|*.*"),
                };
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK)
                {
                    _backdrop.SelectedIndex = st.PreviewBg;
                    return;
                }
                st.PreviewImage = dlg.FileName;
            }
        }
        st.PreviewBg = i;
        _app.Changed();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        // gizliyken gelen ölçümler atlandı; görünür olunca eski değerler bir an bile görünmesin
        _from = _to = _app.Last;
        _lerp.Snap(1);
    }

    /// Overlay'deki gibi: yeni değerler eskisinden yenisine kısa bir sürede akar.
    private void OnData()
    {
        var next = _app.Last;
        if (!Visible || !_app.St.OverlayAnim || !Motion.Enabled || !_to.Ready || !next.Ready)
        {
            _from = _to = next;
            _lerp.Snap(1);
            return;
        }
        _from = Snapshot.Lerp(_from, _to, _lerp.Value);
        _to = next;
        _lerp.Snap(0);
        _lerp.To(1, Math.Clamp(_app.St.IntervalMs / 2, 180, 450));
    }

    private int S(float v) => Ui.S(this, v);

    private Rectangle Stage => new(S(16), S(46), Width - S(32), Height - S(46) - S(70));

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        _backdrop?.SetBounds(S(16), Height - S(48), Width - S(32), _backdrop.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Side);
        using (var pen = new Pen(Ui.Line)) g.DrawLine(pen, 0, 0, 0, Height);
        Ui.DrawSpaced(g, "ÖNİZLEME", Ui.Font(8.25f, true), Ui.Sub, S(17), S(18), S(1.1f));

        var stage = Stage;
        if (stage.Width < 20 || stage.Height < 20) return;

        var st = _app.St;
        var snap = _to.Ready ? Snapshot.Lerp(_from, _to, _lerp.Value) : _app.Last.Ready ? _app.Last : SampleData.Snapshot;
        _renderer.History = _app.History.Count >= 2 ? _app.History : SampleData.History;

        // önce gerçek boyutta ölç; sığmıyorsa o ölçekte yeniden yerleştir ve doğrudan küçük çiz
        float k = DeviceDpi / 96f * st.Scale / 100f;
        _renderer.Configure(k, st);
        var size = _renderer.Measure(snap);
        float room = S(28);
        float fit = Math.Min(1f, Math.Min((stage.Width - room) / (float)size.Width, (stage.Height - room) / (float)size.Height));
        if (fit < 0.999f && fit > 0)
        {
            _renderer.Configure(k * fit, st);
            size = _renderer.Measure(snap);
        }
        if (_buf == null || _buf.Width < size.Width || _buf.Height < size.Height)
        {
            _buf?.Dispose();
            _buf = new Bitmap(Math.Max(1, size.Width + 16), Math.Max(1, size.Height + 16), PixelFormat.Format32bppPArgb);
        }
        using (var bg = Graphics.FromImage(_buf))
        {
            Renderer.Prepare(bg);
            bg.SetClip(new Rectangle(Point.Empty, size));
            _renderer.Draw(bg, snap, size, false);
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var clip = Ui.Round(stage, S(8)))
        {
            var saved = g.Save();
            g.SetClip(clip);
            DrawBackdrop(g, stage);
            int x = stage.X + S(14), y = stage.Y + S(14);
            g.DrawImage(_buf, new Rectangle(x, y, size.Width, size.Height), new Rectangle(0, 0, size.Width, size.Height), GraphicsUnit.Pixel);
            g.Restore(saved);
        }
        using (var frame = Ui.Round(new RectangleF(stage.X + 0.5f, stage.Y + 0.5f, stage.Width - 1, stage.Height - 1), S(8)))
        using (var pen = new Pen(Ui.Line))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawPath(pen, frame);
        }

        string? status = _app.Last.Error != null ? Lang.L("Sensör hatası: ") + _app.Last.Error
            : !_app.Last.Ready ? Lang.L("Sensörler okunana kadar örnek değerler") : null;
        if (status != null)
            TextRenderer.DrawText(g, status, Ui.Font(8.25f), new Rectangle(S(16), stage.Bottom + S(5), stage.Width, S(18)),
                _app.Last.Error != null ? Ui.Danger : Ui.Faint,
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
    }

    private void DrawBackdrop(Graphics g, Rectangle r)
    {
        switch (_app.St.PreviewBg)
        {
            case 0 when Wall(r.Size) is Bitmap wall:
                g.DrawImageUnscaled(wall, r.X, r.Y);
                break;
            case 2:
            {
                using var b = new LinearGradientBrush(r, Color.FromArgb(222, 228, 234), Color.FromArgb(170, 182, 196), 90f);
                g.FillRectangle(b, r);
                break;
            }
            case 3 when Image(r.Size) is Bitmap img:
                g.DrawImageUnscaled(img, r.X, r.Y);
                break;
            default:
            {
                using var b = new LinearGradientBrush(r, Color.FromArgb(58, 64, 74), Color.FromArgb(26, 28, 32), 90f);
                g.FillRectangle(b, r);
                break;
            }
        }
    }

    /// Duvar kâğıdı sahne boyutunda bir kez ölçeklenip saklanır (her karede büyük resmi küçültmek yavaş olurdu).
    private Bitmap? Wall(Size size)
    {
        var src = Wallpaper.Image;
        if (src == null || size.Width < 2 || size.Height < 2) return null;
        if (_wall != null && _wallSrc == src && _wallFor == size) return _wall;
        _wall?.Dispose();
        _wall = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(_wall))
            if (!Wallpaper.DrawSoft(g, new Rectangle(Point.Empty, size), 150, 0.12f, 0.2f, 0.25f))
                Wallpaper.DrawCover(g, new Rectangle(Point.Empty, size), 0.2f, 0.25f, 0.1f);
        _wallSrc = src;
        _wallFor = size;
        return _wall;
    }

    /// Seçilen resim sahneyi dolduracak şekilde (kırparak) bir kez ölçeklenir ve saklanır.
    private Bitmap? Image(Size size)
    {
        string path = _app.St.PreviewImage;
        if (_image != null && _imagePath == path && _imageFor == size) return _image;
        _image?.Dispose();
        _image = null;
        _imagePath = path;
        _imageFor = size;
        if (string.IsNullOrEmpty(path) || !File.Exists(path) || size.Width < 2 || size.Height < 2) return null;
        try
        {
            using var src = new Bitmap(path);
            float sc = Math.Max(size.Width / (float)src.Width, size.Height / (float)src.Height);
            float w = src.Width * sc, h = src.Height * sc;
            var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, new RectangleF((size.Width - w) / 2, (size.Height - h) / 2, w, h));
            _image = bmp;
        }
        catch { _image = null; }
        return _image;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _app.SnapshotArrived -= OnData;
            _app.SettingsChanged -= OnSettings;
            Wallpaper.Ready -= Invalidate;
            _renderer.Dispose();
            _buf?.Dispose();
            _image?.Dispose();
            _wall?.Dispose();
        }
        base.Dispose(disposing);
    }
}
