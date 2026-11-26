using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace ShowMyTemps.UI;

/// "Hazır tasarımlar": her kutu o tasarımın gerçek çizim koduyla, örnek verilerle çizilmiş hâli.
/// Önizlemeler bir kez çizilip saklanır; açık değerler, birim ya da kutu boyutu değişince yenilenir.
/// Çizim tek seferde değil kare kare yapılır, pencere takılmaz; kutular sırayla belirir.
internal sealed class PresetGrid : UiControl
{
    private readonly App _app;
    private readonly Bitmap?[] _thumbs = new Bitmap?[Presets.All.Length];
    private readonly bool[] _stale = new bool[Presets.All.Length];
    private readonly Tween[] _lift, _appear;
    private readonly System.Windows.Forms.Timer _gen = new() { Interval = 24 };
    private double _earliest;
    private string _sig = "";
    private int _hover = -1, _press = -1, _selected = -1;
    private static bool s_expanded;   // oturum boyunca hatırlanır
    private bool _toggleHover, _togglePress;
    private readonly Tween _toggleT;

    public event Action<Preset>? Picked;

    public PresetGrid(App app)
    {
        _app = app;
        _lift = Presets.All.Select((_, i) => new Tween(0, () => InvalidateTile(i))).ToArray();
        _appear = Presets.All.Select((_, i) => new Tween(0, () => InvalidateTile(i))).ToArray();
        Wallpaper.Ready += MarkStale;
        Wallpaper.Preload();
        _gen.Tick += (_, _) => GenerateNext();
        _toggleT = new Tween(0, () => Invalidate(new Rectangle(Width / 2, 0, Width / 2, HeaderH)));
        Height = PreferredHeight(S(540));
    }

    // ================= yerleşim =================

    private int Gap => S(10);
    private int HeaderH => S(46);
    // kutu en az ~196 px: önizleme okunur kalsın; pencere genişledikçe 2'den 5 sütuna kadar
    private int Cols(int w) => Math.Clamp((w + Gap) / (S(196) + Gap), 2, 5);
    private int TileW(int w) => (w - Gap * (Cols(w) - 1)) / Cols(w);
    // önizleme kutuyla birlikte biraz büyür, oranı bozulmaz
    private int ThumbH(int w) => Math.Clamp((int)(TileW(w) * 0.62f), S(104), S(156));
    private int TileH(int w) => ThumbH(w) + S(34);
    // kapalıyken iki sıra görünür
    private bool HasToggle(int w) => Cols(w) * 2 < Presets.All.Length;
    private int VisibleCount(int w) => s_expanded || !HasToggle(w) ? Presets.All.Length : Cols(w) * 2;
    private int VisibleCount() => VisibleCount(Width);
    private int RowsFor(int w) => (VisibleCount(w) + Cols(w) - 1) / Cols(w);
    private int PreferredHeight(int w) => HeaderH + RowsFor(w) * TileH(w) + (RowsFor(w) - 1) * Gap + S(4);

    private Rectangle Tile(int i)
    {
        int cols = Cols(Width), gap = Gap, w = TileW(Width), th = TileH(Width);
        return new Rectangle(i % cols * (w + gap), HeaderH + S(2) + i / cols * (th + gap), w, th);
    }

    private string ToggleText => s_expanded ? Lang.L("Daha az göster") : Lang.F("Tümünü göster ({0})", Presets.All.Length);

    private Rectangle ToggleRect
    {
        get
        {
            if (!HasToggle(Width)) return Rectangle.Empty;
            int w = TextRenderer.MeasureText(ToggleText, Font).Width + S(30);
            return new Rectangle(Width - w, HeaderH - S(34), w, S(30));
        }
    }

    private void Toggle()
    {
        void Change()
        {
            s_expanded = !s_expanded;
            Height = PreferredHeight(Width);
            if (IsHandleCreated) _gen.Start();
            Invalidate();
        }
        if (Parent is Page page) page.AnimateResize(this, Change);
        else Change();
    }

    private Rectangle ThumbRect(Rectangle tile) =>
        new(tile.X + S(6), tile.Y + S(6), tile.Width - S(12), ThumbH(Width) - S(6));

    private int HitTest(Point p)
    {
        int n = VisibleCount();
        for (int i = 0; i < n; i++)
            if (Tile(i).Contains(p)) return i;
        return -1;
    }

    protected override void OnResize(EventArgs e)
    {
        int h = PreferredHeight(Width);
        if (Height != h) Height = h;
        MarkStale();
        base.OnResize(e);
    }

    // ================= durum =================

    /// Ayarlar değişince çağrılır: seçili kutuyu işaretler, gerekirse önizlemeleri yeniler.
    private bool _synced;

    public void SyncSelection()
    {
        int sel = Array.FindIndex(Presets.All, p => p.Matches(_app.St));
        if (sel != _selected) { _selected = sel; Invalidate(); }
        // ilk açılışta seçili tasarım kapalı sıralarda kalıyorsa liste açık gelsin
        if (!_synced)
        {
            _synced = true;
            if (!s_expanded && sel >= VisibleCount()) { s_expanded = true; Height = PreferredHeight(Width); }
        }
        string sig = Signature();
        if (sig != _sig)
        {
            _sig = sig;
            MarkStale();
        }
    }

    private string Signature()
    {
        var st = _app.St;
        var sb = new System.Text.StringBuilder();
        sb.Append(st.Fahrenheit ? 'F' : 'C').Append(st.ShowNames ? 'N' : '-');
        sb.Append(st.CpuWarn).Append(',').Append(st.CpuHot).Append(',').Append(st.GpuWarn).Append(',').Append(st.GpuHot);
        return sb.ToString();
    }

    private void MarkStale()
    {
        for (int i = 0; i < _stale.Length; i++) _stale[i] = true;
        if (IsHandleCreated) _gen.Start();
    }

    private void InvalidateTile(int i)
    {
        if (IsHandleCreated) Invalidate(Rectangle.Inflate(Tile(i), 2, 2));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // pencere açılırken (belirme animasyonu) önizleme çizip takılma yapmasın
        _earliest = Motion.NowMs + 240;
        _gen.Start();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && IsHandleCreated) _gen.Start();
    }

    /// Her tıkta bir önizleme: arada pencere boyanabilir, hiçbir şey donmaz.
    private void GenerateNext()
    {
        // sekme görünmüyorken boşuna çizme; görünür olunca kaldığı yerden devam eder
        if (IsDisposed || !Visible || Width < S(100)) { _gen.Stop(); return; }
        if (Motion.NowMs < _earliest) return;
        int n = VisibleCount();
        int i = Array.FindIndex(_thumbs, 0, n, b => b == null);
        if (i < 0) i = Array.IndexOf(_stale, true, 0, n);
        if (i < 0) { _gen.Stop(); return; }

        bool first = _thumbs[i] == null;
        Bitmap bmp;
        try { bmp = MakeThumb(i, ThumbRect(Tile(i)).Size); }
        catch { _stale[i] = false; return; }
        _thumbs[i]?.Dispose();
        _thumbs[i] = bmp;
        _stale[i] = false;
        if (first)
        {
            _appear[i].Snap(0);
            _appear[i].To(1, 260);
        }
        Invalidate(Tile(i));
    }

    private Bitmap MakeThumb(int index, Size area) =>
        RenderThumb(Presets.All[index], _app.St, area, DeviceDpi / 96f, S(12));

    /// Bir tasarımın küçük önizlemesi: duvar kâğıdı zemininde, gerçek çizim koduyla, örnek verilerle.
    /// Küçük overlay'ler okunur boyutta, büyükler bir köşeden "göz atılır" gibi kırpılarak gösterilir.
    // önizlemede hep aynı, kısa bir değer seti: tasarımlar kutuya sığar, aralarındaki fark görünür
    private static readonly HashSet<string> Showcase = ["fps", "cpu.temp", "cpu.load", "gpu.temp", "gpu.load"];

    internal static Bitmap RenderThumb(Preset preset, Settings baseSt, Size area, float dpi, float pad)
    {
        var st = preset.Preview(baseSt);
        foreach (var it in st.Items) it.On = Showcase.Contains(it.Id);
        st.OverlayTitle = "";
        var bmp = new Bitmap(Math.Max(1, area.Width), Math.Max(1, area.Height), PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        Renderer.Prepare(g);
        DrawBackdrop(g, new Rectangle(Point.Empty, bmp.Size));

        using var r = new Renderer { History = SampleData.History };
        var snap = SampleData.Snapshot;
        r.Configure(dpi, st);
        var full = r.Measure(snap);
        float fit = Math.Min((area.Width - pad * 2) / full.Width, (area.Height - pad * 2) / full.Height);
        // tasarımın tamamı görünsün; çok büyükse bile ortadan kırpılır, köşeden değil
        float scale = Math.Clamp(fit, 0.3f, 1.0f);
        r.Configure(dpi * scale, st);
        var size = r.Measure(snap);
        int x = (int)MathF.Round((area.Width - size.Width) / 2f);
        int y = (int)MathF.Round((area.Height - size.Height) / 2f);
        // Draw kendi zeminini temizlediği için overlay ayrı tampona çizilip üstüne bindirilir
        using var ov = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), PixelFormat.Format32bppPArgb);
        using (var og = Graphics.FromImage(ov))
        {
            Renderer.Prepare(og);
            r.Draw(og, snap, size, false);
        }
        g.DrawImage(ov, new Rectangle(x, y, ov.Width, ov.Height), 0, 0, ov.Width, ov.Height, GraphicsUnit.Pixel);
        return bmp;
    }

    /// Oyun ekranını andıran sakin bir zemin: üstte açık, altta koyu, ortada hafif bir ışık.
    /// Zemin: masaüstü duvar kâğıdının sol üst kısmı (overlay'ler genelde orada durur);
    /// duvar kâğıdı yoksa sade koyu bir geçiş.
    private static void DrawBackdrop(Graphics g, Rectangle r)
    {
        // duvar kâğıdının bulanık hâli: renkleri kalır, ayrıntısı tasarımla yarışmaz
        if (Wallpaper.DrawSoft(g, r, 36, 0.3f, 0.3f, 0.35f)) return;
        using (var b = new LinearGradientBrush(r, Color.FromArgb(60, 66, 76), Color.FromArgb(24, 26, 30), 90f))
            g.FillRectangle(b, r);
        using var band = new SolidBrush(Color.FromArgb(26, 0, 0, 0));
        g.FillRectangle(band, r.X, r.Y + r.Height * 0.7f, r.Width, r.Height * 0.3f);
    }

    // ================= fare =================

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool th = ToggleRect.Contains(e.Location);
        if (th != _toggleHover) { _toggleHover = th; _toggleT.To(th ? 1 : 0, th ? 110 : 180); }
        if (th) Cursor = Cursors.Hand;
        int h = HitTest(e.Location);
        if (h != _hover)
        {
            if (_hover >= 0) _lift[_hover].To(0, 180);
            _hover = h;
            if (h >= 0) _lift[h].To(1, 120);
        }
        Cursor = h >= 0 || th ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_hover >= 0) _lift[_hover].To(0, 180);
        _hover = _press = -1;
        if (_toggleHover) { _toggleHover = false; _toggleT.To(0, 180); }
        _togglePress = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _press = HitTest(e.Location);
            _togglePress = ToggleRect.Contains(e.Location);
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_togglePress && e.Button == MouseButtons.Left && ToggleRect.Contains(e.Location))
        {
            _togglePress = false;
            _press = -1;
            Toggle();
            base.OnMouseUp(e);
            return;
        }
        _togglePress = false;
        int i = HitTest(e.Location);
        bool click = e.Button == MouseButtons.Left && i >= 0 && i == _press;
        _press = -1;
        Invalidate();
        if (click)
        {
            _selected = i;
            Picked?.Invoke(Presets.All[i]);
        }
        base.OnMouseUp(e);
    }

    // ================= çizim =================

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        var nameFont = Ui.Font(9f);

        // başlık: bölüm başlıklarıyla aynı; sağda "tümünü göster"
        Ui.DrawSpaced(g, "HAZIR TASARIMLAR", Ui.Font(8.25f, true), Ui.Sub, S(2), HeaderH - S(22), S(1.1f));
        if (HasToggle(Width))
        {
            var tr0 = ToggleRect;
            float th = _toggleT.Value;
            if (th > 0.01f) Fill(g, Color.FromArgb((int)(255 * th), Ui.FieldHover), tr0, S(7));
            var tc = Ui.Mix(Ui.Sub, Ui.Text, th);
            TextRenderer.DrawText(g, ToggleText, Font, new Rectangle(tr0.X + S(10), tr0.Y, tr0.Width - S(28), tr0.Height), tc,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            float cx = tr0.Right - S(13), cy = tr0.Y + tr0.Height / 2f;
            using var cp = new Pen(tc, Math.Max(1.2f, S(1.4f))) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            float d = s_expanded ? -1 : 1;
            g.DrawLines(cp, [new PointF(cx - S(4), cy - S(2) * d), new PointF(cx, cy + S(2) * d), new PointF(cx + S(4), cy - S(2) * d)]);
        }

        int count = VisibleCount();
        for (int i = 0; i < count; i++)
        {
            var tile = Tile(i);
            if (!e.ClipRectangle.IntersectsWith(tile)) continue;
            float lift = _lift[i].Value;
            bool sel = i == _selected, press = i == _press;

            var rf = new RectangleF(tile.X + 0.5f, tile.Y + 0.5f, tile.Width - 1, tile.Height - 1);
            var fill = press ? Ui.Mix(Ui.Card, Ui.Bg, 0.5f) : Ui.Mix(Ui.Card, Ui.FieldHover, lift * 0.6f);
            Fill(g, fill, rf, S(7));
            if (sel) Stroke(g, Ui.Accent, RectangleF.Inflate(rf, -0.5f, -0.5f), S(7), Math.Max(1.6f, S(1.8f)));
            else Stroke(g, Ui.Mix(Ui.Line, Ui.Sub, lift * 0.55f), rf, S(7));

            var tr = ThumbRect(tile);
            using (var path = Ui.Round(tr, S(5)))
            {
                var bmp = _thumbs[i];
                if (bmp == null)
                {
                    using var ph = new SolidBrush(Ui.Mix(Ui.Card, Ui.Bg, 0.6f));
                    g.FillPath(ph, path);
                }
                else if (_appear[i].Value < 1)
                {
                    // ilk çizildiğinde biraz aşağıdan süzülerek belirir
                    float a = _appear[i].Value;
                    using (var ph = new SolidBrush(Ui.Mix(Ui.Card, Ui.Bg, 0.6f))) g.FillPath(ph, path);
                    using var ia = new ImageAttributes();
                    ia.SetColorMatrix(new ColorMatrix { Matrix33 = a });
                    var clip = g.Save();
                    g.SetClip(path);
                    g.DrawImage(bmp, new Rectangle(tr.X, tr.Y + (int)((1 - a) * S(6)), bmp.Width, bmp.Height),
                        0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
                    g.Restore(clip);
                }
                else
                {
                    // yuvarlak köşeler yumuşak olsun diye doku fırçasıyla doldurulur
                    using (var ph = new SolidBrush(Ui.Mix(Ui.Card, Ui.Bg, 0.6f))) g.FillPath(ph, path);
                    using var tb = new TextureBrush(bmp, WrapMode.Clamp);
                    tb.TranslateTransform(tr.X, tr.Y);
                    g.FillPath(tb, path);
                }
                // üstte ince bir parlaklık çizgisi, kenarlarda hafif çerçeve
                using var pen = new Pen(Color.FromArgb(sel ? 0 : 28, 255, 255, 255));
                g.DrawPath(pen, path);
            }

            // ad + seçiliyse onay işareti
            var label = new Rectangle(tile.X + S(10), tr.Bottom + S(2), tile.Width - S(20), tile.Bottom - tr.Bottom - S(2));
            DrawText(g, Presets.All[i].Name, nameFont, sel || lift > 0.5f ? Ui.Text : Ui.Sub, label);
            if (sel) DrawCheck(g, new PointF(tile.Right - S(17), label.Y + label.Height / 2f));
        }
    }

    private void DrawCheck(Graphics g, PointF c)
    {
        float d = S(16);
        var r = new RectangleF(c.X - d / 2, c.Y - d / 2, d, d);
        using (var b = new SolidBrush(Ui.Accent)) g.FillEllipse(b, r);
        using var pen = new Pen(Ui.AccentText, Math.Max(1.3f, S(1.5f)))
        {
            StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round,
        };
        g.DrawLines(pen,
        [
            new PointF(r.X + d * 0.28f, r.Y + d * 0.52f),
            new PointF(r.X + d * 0.44f, r.Y + d * 0.67f),
            new PointF(r.X + d * 0.73f, r.Y + d * 0.36f),
        ]);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Wallpaper.Ready -= MarkStale;
            _gen.Dispose();
            foreach (var b in _thumbs) b?.Dispose();
        }
        base.Dispose(disposing);
    }
}
