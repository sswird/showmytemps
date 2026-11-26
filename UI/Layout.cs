namespace ShowMyTemps.UI;

/// Kaydırılabilir ayar sayfası. Art arda eklenen Row'lar tek bir karta toplanır;
/// araya başlık ya da başka bir kontrol girince yeni kart başlar.
/// İçerik ortalanır; AllowColumns açıksa ve pencere yeterince genişse bölümler (başlık + kartı)
/// iki sütuna dağılır. Hangi bölümün hangi sütunda olduğu bir kez belirlenir, bölüm açılıp
/// kapandıkça yer değiştirmez. Wide ile işaretlenenler iki sütunu birden kaplar.
internal sealed class Page : Panel
{
    private readonly List<Control> _items = [];
    private readonly HashSet<Control> _collapsed = [];
    private readonly HashSet<Control> _wide = [];
    // bizim gizlediklerimiz: Visible'ı sorgulamıyoruz (sayfa gizliyken hep false döner, boşuna ShowWindow çağrılırdı)
    private readonly HashSet<Control> _hiddenNow = [];
    private readonly Dictionary<Control, int> _col = [];
    private Card? _card;
    private bool _inLayout, _batch, _assignDirty = true, _pending;
    private int _suspend;
    private int _cols = 1;

    /// Geniş pencerede bölümler iki sütuna dağılabilir.
    public bool AllowColumns { get; init; }

    /// Tek sütunda içeriğin en fazla genişliği (96 dpi pikseli).
    public int MaxWidth { get; init; } = 760;

    /// En son açılan kart (katlanabilir bölümler için).
    public Card? LastCard => _card;

    private RevealLayer? _fx;

    /// Bu öğeyle başlayan bölüm iki sütunu birden kaplar.
    public void Wide(Control c)
    {
        _wide.Add(c);
        _assignDirty = true;
        if (!_batch) Relayout();
    }

    /// Sayfa kurulurken her eklemede yeniden yerleştirme yapılmasın; sonda bir kez yapılır.
    public void BeginBatch() => _batch = true;

    public void EndBatch()
    {
        _batch = false;
        _assignDirty = true;
        Relayout();
    }

    /// Ayarlar eşitlenirken art arda gelen boy değişiklikleri tek yerleşimde toplanır: her pencere bir kez taşınır
    /// (her taşıma bir Windows çağrısı; zincirleme yerleşim onlarca gereksiz taşıma demek).
    public void Suspend() => _suspend++;

    public void Resume()
    {
        if (_suspend == 0 || --_suspend > 0 || !_pending) return;
        _pending = false;
        Relayout();
    }

    /// Animasyon öncesi/sonrası görüntü için: bekleyen yerleşimi hemen yap.
    private void Flush()
    {
        if (_batch) return;
        _pending = false;
        int s = _suspend;
        _suspend = 0;
        try { Relayout(); }
        finally { _suspend = s; }
    }

    /// Bir öğeyi gizler/gösterir; gizliyken yer kaplamaz. animate: yükseklik animasyonuyla açılıp kapanır.
    public void SetCollapsed(Control c, bool collapsed, bool animate = false)
    {
        if (collapsed == _collapsed.Contains(c)) return;
        bool can = animate && Motion.Enabled && IsHandleCreated && Visible && Parent != null && ClientSize.Height > 0;
        Shot? before = null;
        if (can) try { before = new Shot(this); } catch { before = null; }

        int top = 0, h0 = 0, h1 = 0;
        if (collapsed) { top = c.Top; h0 = c.Height; _collapsed.Add(c); }
        else _collapsed.Remove(c);
        if (before != null) Flush();
        else Relayout();
        if (!collapsed) { top = c.Top; h1 = c.Height; }

        if (before == null) return;
        if (top < 0 || top >= ClientSize.Height) { before.Dispose(); return; }
        Shot after;
        try { after = new Shot(this); }
        catch { before.Dispose(); return; }
        // sadece öğenin bulunduğu sütun kayar; yandaki sütun yerinde kalır
        Fx().Reveal(new Rectangle(Left + c.Left, Top + top, c.Width, ClientSize.Height - top), before, after, c.Left, top, h0, h1);
    }

    /// Bir öğenin yüksekliği değişirken (ör. "tümünü göster") alttakiler yumuşakça kayar.
    public void AnimateResize(Control c, Action change)
    {
        bool can = Motion.Enabled && IsHandleCreated && Visible && Parent != null && ClientSize.Height > 0;
        if (!can) { change(); return; }
        Shot before;
        try { before = new Shot(this); }
        catch { change(); return; }
        int h0 = c.Height;
        change();
        Flush();
        int h1 = c.Height;
        int common = Math.Min(h0, h1), top = c.Top + common;
        if (h0 == h1 || top < 0 || top >= ClientSize.Height) { before.Dispose(); return; }
        Shot after;
        try { after = new Shot(this); }
        catch { before.Dispose(); return; }
        Fx().Reveal(new Rectangle(Left + c.Left, Top + top, c.Width, ClientSize.Height - top), before, after, c.Left, top, h0 - common, h1 - common);
    }

    /// Satırların görünüp kaybolması gibi yerleşim değişikliklerini yumuşak bir geçişle yapar.
    public void Morph(Action change)
    {
        bool can = Motion.Enabled && IsHandleCreated && Visible && Parent != null && ClientSize.Height > 0;
        if (!can) { change(); return; }
        Shot before;
        try { before = new Shot(this); }
        catch { change(); return; }
        change();
        Flush();
        Shot after;
        try { after = new Shot(this); }
        catch { before.Dispose(); return; }
        Fx().Crossfade(new Rectangle(Left, Top, ClientSize.Width, ClientSize.Height), before, after);
    }

    private RevealLayer Fx()
    {
        if (_fx == null || _fx.IsDisposed || _fx.Parent != Parent)
        {
            _fx = new RevealLayer();
            Parent!.Controls.Add(_fx);
        }
        return _fx;
    }

    public Page()
    {
        AutoScroll = true;
        DoubleBuffered = true;
        BackColor = Ui.Bg;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.Scrollbars(Handle, !Ui.IsLight);
        AutoScrollMargin = new Size(0, Ui.S(this, 24));
    }

    /// Art arda eklenen satırlar aynı karta girer.
    public Row Add(Row row)
    {
        if (_card == null)
        {
            _card = new Card();
            AddDirect(_card);
        }
        _card.Add(row);
        return row;
    }

    public T Add<T>(T c) where T : Control
    {
        _card = null;
        AddDirect(c);
        return c;
    }

    private void AddDirect(Control c)
    {
        _items.Add(c);
        Controls.Add(c);
        c.SizeChanged += (_, _) => { if (!_batch) Relayout(); };
        _assignDirty = true;
        if (!_batch) Relayout();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Relayout();
    }

    private static bool IsHeader(Control c) => c is SectionHeader or FoldHeader or ItemGroup;

    /// Bölümler: bir başlıkla (ya da geniş öğeyle) başlayıp bir sonrakine kadar süren öğeler.
    private List<List<Control>> Blocks()
    {
        var blocks = new List<List<Control>>();
        foreach (var c in _items)
        {
            bool start = blocks.Count == 0 || IsHeader(c) || _wide.Contains(c);
            if (start) blocks.Add([c]);
            else blocks[^1].Add(c);
        }
        return blocks;
    }

    /// İki bölümün yerini değiştirir (Veriler'de bir grup yukarı/aşağı taşınınca).
    /// Sütunlarını da değiştirirler: her biri ötekinin yerine geçer, diğer bölümler kıpırdamaz.
    public void SwapBlocks(Control a, Control b)
    {
        var blocks = Blocks();
        int ia = blocks.FindIndex(x => x[0] == a), ib = blocks.FindIndex(x => x[0] == b);
        if (ia < 0 || ib < 0 || ia == ib) return;
        (blocks[ia], blocks[ib]) = (blocks[ib], blocks[ia]);
        _items.Clear();
        foreach (var bl in blocks) _items.AddRange(bl);
        if (_col.TryGetValue(a, out int ca) && _col.TryGetValue(b, out int cb)) { _col[a] = cb; _col[b] = ca; }
        Relayout();
    }

    /// Sütunları dengeler: her bölüm o an daha kısa olan sütuna; geniş bölümden sonra iki sütun hizalanır.
    private void Assign(List<List<Control>> blocks, int colW)
    {
        _col.Clear();
        int h0 = 0, h1 = 0;
        foreach (var b in blocks)
        {
            if (_wide.Contains(b[0])) { h0 = h1 = Math.Max(h0, h1); continue; }
            int bh = 0;
            foreach (var c in b)
            {
                if (_collapsed.Contains(c)) continue;
                // yükseklik genişliğe bağlı (yazılar sarılır): önce sütun genişliğine getir, sonra ölç
                if (c.Width != colW) c.Width = colW;
                bh += c.Height;
            }
            int col = h1 < h0 ? 1 : 0;
            _col[b[0]] = col;
            if (col == 0) h0 += bh; else h1 += bh;
        }
        _assignDirty = false;
    }

    private void Relayout()
    {
        if (_inLayout || _batch) return;
        if (_suspend > 0) { _pending = true; return; }
        _inLayout = true;
        try
        {
            int pad = Ui.S(this, 20), gap = Ui.S(this, 22);
            int avail = Math.Max(Ui.S(this, 200), ClientSize.Width - pad * 2);
            int cols = AllowColumns && avail >= Ui.S(this, 1140) ? 2 : 1;
            if (cols != _cols) { _cols = cols; _assignDirty = true; }
            int colW = cols == 2 ? Math.Min((avail - gap) / 2, Ui.S(this, 620)) : Math.Min(avail, Ui.S(this, MaxWidth));
            int total = cols == 2 ? colW * 2 + gap : colW;
            int x0 = pad + Math.Max(0, (avail - total) / 2);
            int top = AutoScrollPosition.Y + Ui.S(this, 12);

            var blocks = Blocks();
            if (cols == 2 && _assignDirty) Assign(blocks, colW);
            int y0 = top, y1 = top;
            // Visible'a bakmıyoruz (sayfa gizliyken de yerleşsin); sadece bizim gizlediklerimizi atlıyoruz
            foreach (var b in blocks)
            {
                bool wide = cols == 1 || _wide.Contains(b[0]);
                int col = wide ? 0 : _col.GetValueOrDefault(b[0]);
                int bx = wide ? x0 : x0 + col * (colW + gap);
                int bw = wide ? total : colW;
                int y = wide ? Math.Max(y0, y1) : col == 0 ? y0 : y1;
                foreach (var c in b)
                {
                    bool hide = _collapsed.Contains(c);
                    if (_hiddenNow.Contains(c) != hide)
                    {
                        if (hide) _hiddenNow.Add(c);
                        else _hiddenNow.Remove(c);
                        c.Visible = !hide;
                    }
                    if (hide) continue;
                    c.SetBounds(bx, y, bw, c.Height);
                    y += c.Height;
                }
                if (wide) y0 = y1 = y;
                else if (col == 0) y0 = y;
                else y1 = y;
            }
        }
        finally { _inLayout = false; }
    }
}

/// Satırları taşıyan kart. Satır başlıklarını ve aralarındaki çizgileri kart kendisi çizer;
/// satırın kontrolü doğrudan kartın içindedir (satır başına ayrı pencere yok).
internal sealed class Card : Panel
{
    private readonly List<Row> _rows = [];
    private bool _inLayout;
    private static Font? s_titleFont;
    private static int s_titleH;

    public Card()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        BackColor = Ui.Card;
    }

    private int Rad => Ui.S(this, 8);
    private int PadX => Ui.S(this, 14);

    private static int TitleH
    {
        get
        {
            var f = Ui.Font(9.25f);
            if (f != s_titleFont)
            {
                s_titleFont = f;
                s_titleH = TextRenderer.MeasureText("Ag", f).Height;
            }
            return s_titleH;
        }
    }

    public void Add(Row r)
    {
        r.Owner = this;
        _rows.Add(r);
        Controls.Add(r.Control);
        r.Control.SizeChanged += (_, _) => Relayout();
        Relayout();
    }

    internal void InvalidateRow(Row r)
    {
        if (!r.Bounds.IsEmpty) Invalidate(r.Bounds);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Relayout();
    }

    private int TextWidth(Row r, int w) =>
        Math.Max(Ui.S(this, 60), Stacked(r, w) ? w - PadX * 2 : w - PadX * 2 - r.Control.Width - Ui.S(this, 16));

    /// Kontrol başlığın yanına sığmıyorsa satır kendiliğinden alt alta dizilir.
    private bool Stacked(Row r, int w) =>
        r.Stacked || w - PadX * 2 - r.Control.Width - Ui.S(this, 16) < r.TitleWidth(Ui.Font(9.25f));

    /// Açıklamanın kutusu başlığın kutusuna göre ne kadar aşağıda: başlığın taban çizgisi ile açıklamanın
    /// büyük harf üstü arasında harf yüksekliğine göre küçük bir boşluk kalır (GDI kutuları bu yazı tipinde çok yüksek).
    private static int DescTop
    {
        get
        {
            var t = Ui.Ink(Ui.Font(9.25f));
            var d = Ui.Ink(Ui.Font(8.25f));
            int gap = (int)MathF.Round((d.Baseline - d.CapTop) * 1.25f);
            return t.Baseline + gap - d.CapTop;
        }
    }

    private int TextH(Row r, int w)
    {
        int d = r.DescHeight(TextWidth(r, w));
        return d > 0 ? Math.Max(TitleH, DescTop + d) : TitleH;
    }

    internal void Relayout()
    {
        if (_inLayout) return;
        _inLayout = true;
        try
        {
            int pad = Rad, padX = PadX, w = Math.Max(10, Width - 2);
            int y = pad;
            bool moved = false;
            foreach (var r in _rows)
            {
                var c = r.Control;
                if (r.Shown == r.Collapsed)
                {
                    r.Shown = !r.Collapsed;
                    c.Visible = r.Shown;
                }
                if (r.Collapsed)
                {
                    if (!r.Bounds.IsEmpty) { r.Bounds = Rectangle.Empty; moved = true; }
                    continue;
                }
                int padV = Ui.S(this, r.Compact ? 4 : 9);
                int textH = TextH(r, w);
                int h;
                if (Stacked(r, w))
                {
                    int cw = w - padX * 2;
                    if (r.Stretch && c.Width != cw) c.Width = cw;
                    int cy = padV + textH + Ui.S(this, 8);
                    c.Location = new Point(1 + padX, y + cy);
                    h = cy + c.Height + padV;
                }
                else
                {
                    h = Math.Max(textH, c.Height) + padV * 2;
                    c.Location = new Point(1 + w - padX - c.Width, y + (h - c.Height) / 2);
                }
                var bounds = new Rectangle(1, y, w, h);
                if (bounds != r.Bounds) { r.Bounds = bounds; moved = true; }
                y += h;
            }
            int total = y + pad;
            if (Height != total) Height = total;
            if (moved) Invalidate();
        }
        finally { _inLayout = false; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Bg);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var path = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Rad))
        {
            using (var b = new SolidBrush(Ui.Card)) g.FillPath(b, path);
            using (var pen = new Pen(Ui.Mix(Ui.Line, Ui.Card, Ui.IsLight ? 0f : 0.35f))) g.DrawPath(pen, path);
        }
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;

        int padX = PadX, titleH = TitleH, last = _rows.FindLastIndex(r => !r.Collapsed);
        using var line = new Pen(Ui.Mix(Ui.Line, Ui.Card, 0.25f));
        for (int i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i];
            var b = r.Bounds;
            if (r.Collapsed || b.IsEmpty || !e.ClipRectangle.IntersectsWith(b)) continue;
            int padV = Ui.S(this, r.Compact ? 4 : 9);
            int tw = TextWidth(r, b.Width);
            int descH = r.DescHeight(tw);
            int textH = TextH(r, b.Width);
            int top = b.Y + (Stacked(r, b.Width) ? padV : (b.Height - textH) / 2);
            TextRenderer.DrawText(g, r.Title, Ui.Font(9.25f), new Rectangle(b.X + padX, top, tw, titleH), Ui.Text,
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            if (descH > 0) Ui.DrawWrapped(g, r.DescLines, Ui.Font(8.25f), Ui.Sub, b.X + padX, top + DescTop, tw);
            if (i < last) g.DrawLine(line, b.X + padX, b.Bottom - 1, b.Right, b.Bottom - 1);
        }
    }
}

internal sealed class PageHeader : Control
{
    public PageHeader(string title)
    {
        Text = title;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Height = Ui.S(this, 46);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Ui.Bg);
        TextRenderer.DrawText(e.Graphics, Text, Ui.Title(15f), new Point(-Ui.S(this, 1), 0), Ui.Text, TextFormatFlags.NoPrefix);
    }
}

internal sealed class SectionHeader : Control
{
    public SectionHeader(string text)
    {
        Text = text;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Height = Ui.S(this, 46);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Ui.Bg);
        Ui.DrawSpaced(e.Graphics, Text, Ui.Font(8.25f, true), Ui.Sub, Ui.S(this, 2), Height - Ui.S(this, 22), Ui.S(this, 1.1f));
    }
}

/// Düz metin (birkaç satıra sarılır).
internal sealed class Note : Control
{
    public Note(string text)
    {
        Text = text;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = Ui.S(this, 32);
    }

    private List<string> _lines = [];
    private int _wrapW = -1;
    private string _wrapText = "";

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Fit();
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Fit();
        Invalidate();
    }

    private void Fit()
    {
        if (Width <= 0) return;
        var f = Ui.Font(8.5f);
        string t = Lang.L(Text);
        if (Width != _wrapW || t != _wrapText)
        {
            _wrapW = Width;
            _wrapText = t;
            _lines = t.Length == 0 ? [] : Ui.Wrap(t, f, Width);
        }
        int h = Ui.WrappedHeight(Math.Max(1, _lines.Count), f) + Ui.S(this, 12);
        if (h != Height) Height = h;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Ui.Bg);
        Ui.DrawWrapped(e.Graphics, _lines, Ui.Font(8.5f), Ui.Sub, 0, Ui.S(this, 6), Width);
    }
}

/// Kartta bir satır: solda başlık (ve varsa kısa açıklama), sağda kontrol; Stacked ise kontrol altta.
/// Kendi penceresi yoktur: yazısını kart çizer, kontrol doğrudan kartın içindedir.
internal sealed class Row
{
    private string _title;
    private bool _collapsed;
    private int _descW = -1, _descH;
    internal Card? Owner;
    internal Rectangle Bounds;
    internal bool Shown = true;

    public Control Control { get; }
    public string? Desc { get; }
    public bool Stacked { get; }
    public bool Stretch { get; }

    /// Uzun listeler için daha alçak satır.
    public bool Compact { get; init; }

    public string Title
    {
        get => _title;
        set
        {
            value = Lang.L(value);
            if (_title == value) return;
            _title = value;
            Owner?.InvalidateRow(this);
        }
    }

    /// Gizliyken kartta yer kaplamaz.
    public bool Collapsed
    {
        get => _collapsed;
        set
        {
            if (_collapsed == value) return;
            _collapsed = value;
            Owner?.Relayout();
        }
    }

    public Row(string title, string? desc, Control ctl, bool stacked = false, bool stretch = false)
    {
        _title = Lang.L(title);
        Desc = desc == null ? null : Lang.L(desc);
        Control = ctl;
        Stacked = stacked;
        Stretch = stretch;
    }

    internal List<string> DescLines = [];
    private string _titleWFor = "";
    private Font? _titleWFont;
    private int _titleW;

    internal int TitleWidth(Font f)
    {
        if (_titleWFor != _title || _titleWFont != f)
        {
            _titleWFor = _title;
            _titleWFont = f;
            _titleW = TextRenderer.MeasureText(_title, f).Width;
        }
        return _titleW;
    }

    /// Açıklamanın verilen genişlikteki yüksekliği (ölçüm pahalı, son sonuç saklanır).
    internal int DescHeight(int width)
    {
        if (string.IsNullOrEmpty(Desc)) return 0;
        if (width != _descW)
        {
            _descW = width;
            var f = Ui.Font(8.25f);
            DescLines = Ui.Wrap(Desc, f, width);
            _descH = Ui.WrappedHeight(DescLines.Count, f);
        }
        return _descH;
    }
}

/// Yan yana birkaç küçük kontrol.
internal sealed class Pair : Panel
{
    public Pair(params Control[] items)
    {
        int x = 0, h = 0;
        foreach (var c in items)
        {
            c.Location = new Point(x, 0);
            Controls.Add(c);
            x += c.Width + Ui.S(this, 8);
            h = Math.Max(h, c.Height);
        }
        Size = new Size(x - Ui.S(this, 8), h);
    }
}
