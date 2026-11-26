using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace ShowMyTemps.UI;

/// Kendi çizen kontrollerin ortak tabanı.
internal abstract class UiControl : Control
{
    protected bool Hover;
    protected readonly Tween HoverT;

    protected UiControl()
    {
        HoverT = new Tween(0, Invalidate);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        ForeColor = Ui.Text;
        Font = Ui.Font(9f);
        Cursor = Cursors.Hand;
    }

    protected int S(float v) => Ui.S(this, v);

    /// En az bir kez çizildi mi? Hiç görünmemiş kontrol durum değişikliğini animasyonsuz alır;
    /// yoksa sayfa ilk açılırken anahtarlar ve seçiciler kendi kendine kayardı.
    protected bool Painted { get; private set; }
    protected bool CanAnimate => Painted && IsHandleCreated && Visible;

    protected Graphics Begin(PaintEventArgs e)
    {
        Painted = true;
        var g = e.Graphics;
        Atmos.Paint(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        return g;
    }

    protected static void Fill(Graphics g, Color c, RectangleF r, float rad)
    {
        using var p = Ui.Round(r, rad);
        using var b = new SolidBrush(c);
        g.FillPath(b, p);
    }

    protected static void Stroke(Graphics g, Color c, RectangleF r, float rad, float w = 1f)
    {
        using var p = Ui.Round(r, rad);
        using var pen = new Pen(c, w);
        g.DrawPath(pen, p);
    }

    protected void DrawText(Graphics g, string text, Font f, Color c, Rectangle r,
        TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.Left)
    {
        TextRenderer.DrawText(g, Lang.L(text), f, r, c,
            flags | TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
    }

    protected Color HoverFill => Ui.Mix(Ui.Field, Ui.FieldHover, HoverT.Value);

    /// Düğme benzeri kontrollerin ortak zemini: dolgu + ince kenar.
    protected void Box(Graphics g, Color fill, Color? border = null)
    {
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Fill(g, fill, r, S(4));
        Stroke(g, border ?? Ui.Line, r, S(4));
    }

    protected override void OnMouseEnter(EventArgs e) { Hover = true; HoverT.To(1, 90); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hover = false; HoverT.To(0, 150); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
}

// ======================================================================

/// Windows 11 tarzı anahtar: solunda "Açık" / "Kapalı" yazar.
internal sealed class Toggle : UiControl
{
    private bool _on;
    private readonly Tween _pos;

    public event EventHandler? CheckedChanged;

    public Toggle()
    {
        _pos = new Tween(0, Invalidate);
        Size = new Size(S(42), S(22));
        TabStop = true;
    }

    public bool Checked
    {
        get => _on;
        set
        {
            if (_on == value) return;
            _on = value;
            if (CanAnimate) _pos.To(value ? 1 : 0, 180);
            else _pos.Snap(value ? 1 : 0);
        }
    }

    private void Flip()
    {
        Checked = !Checked;
        CheckedChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnClick(EventArgs e) { Focus(); Flip(); base.OnClick(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space) Flip();
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        float pos = _pos.Value, hover = HoverT.Value;
        var r = new RectangleF(0.5f, (Height - S(20)) / 2f + 0.5f, Width - 1.5f, S(20) - 1f);
        float rad = r.Height / 2;

        // zemin kapalıdan açığa doğru renk değiştirir; kenar çizgisi açılırken kaybolur
        var off = Ui.Mix(Ui.Field, Ui.FieldHover, hover);
        var on = Ui.Mix(Ui.Accent, Ui.IsLight ? Color.Black : Color.White, 0.08f * hover);
        Fill(g, Ui.Mix(off, on, pos), r, rad);
        if (pos < 0.99f) Stroke(g, Color.FromArgb((int)(200 * (1 - pos)), Ui.Sub), r, rad);
        if (Focused && ShowFocusCues) Stroke(g, Ui.Text, RectangleF.Inflate(r, S(2), S(2)), rad + S(2));

        float d = S(12) + S(2) * hover;
        float left = r.X + S(4) + (S(12) - d) / 2 + 1;
        float right = r.Right - S(4) - S(12) + (S(12) - d) / 2;
        float x = left + (right - left) * pos;
        using var knob = new SolidBrush(Ui.Mix(Ui.Sub, Ui.AccentText, pos));
        g.FillEllipse(knob, x, r.Y + (r.Height - d) / 2, d, d);
    }
}

// ======================================================================

internal sealed class Segmented : UiControl
{
    private readonly string[] _items;
    private int _sel = -1, _hover = -1, _press = -1;

    /// true ise seçim tutulmaz, her parça bir düğme gibi çalışır.
    public bool ActionMode { get; init; }
    public event Action<int>? Picked;

    private readonly Tween _pill;

    public Segmented(params string[] items)
    {
        _items = items.Select(Lang.L).ToArray();
        _pill = new Tween(-1, Invalidate, Motion.Standard);
        Height = S(28);
        int each = items.Length == 0 ? 0 : items.Max(t => TextRenderer.MeasureText(t, Font).Width) + S(20);
        Width = each * items.Length + S(4);
        TabStop = false;
    }

    public int SelectedIndex
    {
        get => _sel;
        set
        {
            if (_sel == value) return;
            int old = _sel;
            _sel = value;
            if (old < 0 || value < 0 || !CanAnimate) _pill.Snap(value);
            else _pill.To(value, 220);
            Invalidate();
        }
    }

    private RectangleF Seg(int i)
    {
        float inset = S(2);
        float w = (Width - inset * 2) / _items.Length;
        return new RectangleF(inset + i * w, inset, w, Height - inset * 2);
    }

    private int HitTest(Point p)
    {
        for (int i = 0; i < _items.Length; i++)
            if (Seg(i).Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitTest(e.Location);
        if (h != _hover) { _hover = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _press = HitTest(e.Location);
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        int i = HitTest(e.Location);
        if (i >= 0 && i == _press)
        {
            if (!ActionMode) SelectedIndex = i;
            Picked?.Invoke(i);
        }
        _press = -1;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        Box(g, Ui.Field);
        float pill = _pill.Value;
        bool showPill = !ActionMode && _sel >= 0 && pill > -0.5f;
        for (int i = 0; i < _items.Length; i++)
        {
            bool underPill = showPill && Math.Abs(pill - i) < 0.5f;
            if (i == _press) Fill(g, Ui.Raised, Seg(i), S(3));
            else if (i == _hover && !underPill) Fill(g, Ui.FieldHover, Seg(i), S(3));
        }
        if (showPill)
        {
            var a = Seg(0);
            Fill(g, Ui.Raised, new RectangleF(a.X + pill * a.Width, a.Y, a.Width, a.Height), S(3));
        }
        for (int i = 0; i < _items.Length; i++)
        {
            float near = showPill ? Math.Clamp(1 - Math.Abs(pill - i), 0, 1) : 0;
            var color = Ui.Mix(i == _hover || i == _press ? Ui.Text : Ui.Sub, Ui.Text, near);
            DrawText(g, _items[i], Font, color, Rectangle.Round(Seg(i)),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}

// ======================================================================

internal sealed class Slider : UiControl
{
    private int _value;
    private bool _drag;

    public int Min { get; init; }
    public int Max { get; init; } = 100;
    public int Step { get; init; } = 1;
    public Func<int, string> Format { get; init; } = v => v.ToString();
    public event Action<int>? ValueChanged;

    public Slider()
    {
        Size = new Size(S(200), S(24));
        TabStop = true;
    }

    public int Value
    {
        get => _value;
        set { value = Math.Clamp(value, Min, Max); if (_value != value) { _value = value; Invalidate(); } }
    }

    private int LabelW => S(52);
    private float X0 => S(9);
    private float X1 => Width - LabelW - S(9);

    private void SetFromX(int x)
    {
        float t = Math.Clamp((x - X0) / Math.Max(1, X1 - X0), 0, 1);
        Commit(Min + (int)Math.Round(t * (Max - Min) / Step) * Step);
    }

    private void Commit(int v)
    {
        v = Math.Clamp(v, Min, Max);
        if (v == _value) return;
        _value = v;
        Invalidate();
        ValueChanged?.Invoke(v);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        if (e.Button == MouseButtons.Left && e.X < X1 + S(9)) { _drag = true; SetFromX(e.X); }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag) SetFromX(e.X);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e) { _drag = false; Invalidate(); base.OnMouseUp(e); }

    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right || base.IsInputKey(k);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left) Commit(_value - Step);
        else if (e.KeyCode == Keys.Right) Commit(_value + Step);
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        float cy = Height / 2f, th = S(4);
        float t = Max == Min ? 0 : (float)(_value - Min) / (Max - Min);
        float kx = X0 + (X1 - X0) * t;

        Fill(g, Ui.Sub, new RectangleF(X0, cy - th / 2, X1 - X0, th), th / 2);
        if (kx > X0) Fill(g, Ui.Accent, new RectangleF(X0, cy - th / 2, kx - X0, th), th / 2);

        float outer = S(9);
        using (var b = new SolidBrush(Ui.Raised)) g.FillEllipse(b, kx - outer, cy - outer, outer * 2, outer * 2);
        using (var p = new Pen(Ui.Line)) g.DrawEllipse(p, kx - outer, cy - outer, outer * 2, outer * 2);
        float inner = _drag ? S(4) : S(4.5f) + S(1.2f) * HoverT.Value;
        using (var b = new SolidBrush(Ui.Accent)) g.FillEllipse(b, kx - inner, cy - inner, inner * 2, inner * 2);

        DrawText(g, Format(_value), Font, Ui.Sub, new Rectangle(Width - LabelW, 0, LabelW, Height),
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }
}

// ======================================================================

internal sealed class Stepper : UiControl
{
    private int _value, _hoverZone = -1;

    public int Min { get; init; }
    public int Max { get; init; } = 100;
    public int Step { get; init; } = 1;
    public string Suffix { get; init; } = "";
    public Color? ValueColor { get; init; }
    public event Action<int>? ValueChanged;

    public Stepper()
    {
        Size = new Size(S(88), S(26));
    }

    public int Value
    {
        get => _value;
        set { value = Math.Clamp(value, Min, Max); if (_value != value) { _value = value; Invalidate(); } }
    }

    private int Zone(Point p) => p.X < S(26) ? 0 : p.X > Width - S(26) ? 2 : 1;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int z = Zone(e.Location);
        if (z != _hoverZone) { _hoverZone = z; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hoverZone = -1; base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int z = Zone(e.Location);
        int v = Math.Clamp(z == 0 ? _value - Step : z == 2 ? _value + Step : _value, Min, Max);
        if (v != _value) { _value = v; Invalidate(); ValueChanged?.Invoke(v); }
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        Box(g, Ui.Field);
        int z = S(26);
        if (_hoverZone == 0) Fill(g, Ui.FieldHover, new RectangleF(S(2), S(2), z - S(3), Height - S(5)), S(3));
        if (_hoverZone == 2) Fill(g, Ui.FieldHover, new RectangleF(Width - z + S(1), S(2), z - S(3), Height - S(5)), S(3));

        using (var pen = new Pen(Ui.Sub, Math.Max(1.2f, S(1.3f))))
        {
            float cy = Height / 2f, l = S(3.5f);
            float cx0 = z / 2f, cx2 = Width - z / 2f;
            g.DrawLine(pen, cx0 - l, cy, cx0 + l, cy);
            g.DrawLine(pen, cx2 - l, cy, cx2 + l, cy);
            g.DrawLine(pen, cx2, cy - l, cx2, cy + l);
        }
        DrawText(g, _value + Suffix, Font, ValueColor ?? Ui.Text,
            new Rectangle(z, 0, Width - z * 2, Height), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

// ======================================================================

internal sealed class UiButton : UiControl
{
    public bool Danger { get; set; }

    public UiButton(string text)
    {
        Text = text;
        Height = S(28);
        FitWidth();
        TabStop = true;
    }

    private bool _down;

    public void FitWidth() => Width = Math.Max(S(84), TextRenderer.MeasureText(Lang.L(Text), Font).Width + S(28));

    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnTextChanged(EventArgs e) { FitWidth(); Invalidate(); base.OnTextChanged(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) OnClick(EventArgs.Empty);
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        Box(g, _down ? Ui.Mix(Ui.Field, Ui.Bg, 0.5f) : HoverFill, Danger ? Color.FromArgb(150, Ui.Danger) : null);
        DrawText(g, Text, Font, Danger ? Ui.Danger : Ui.Text, ClientRectangle,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

// ======================================================================

internal sealed class DropButton : UiControl
{
    public List<(string Text, object? Value)> Items { get; } = [];
    public Func<object?, Font?>? ItemFont { get; init; }
    public Func<object?, Image?>? ItemImage { get; init; }
    public event Action<object?>? Picked;
    private object? _selected;

    public DropButton()
    {
        Size = new Size(S(200), S(28));
        TabStop = true;
    }

    public object? Selected
    {
        get => _selected;
        set { _selected = value; Invalidate(); }
    }

    private string Current => Items.FirstOrDefault(i => Equals(i.Value, _selected)).Text ?? "";

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        var menu = DarkMenu.Create();
        if (ItemImage != null) menu.ShowImageMargin = true;
        foreach (var (text, value) in Items)
        {
            var mi = new ToolStripMenuItem(Lang.L(text)) { Checked = Equals(value, _selected) };
            if (ItemFont?.Invoke(value) is Font f) mi.Font = f;
            if (ItemImage?.Invoke(value) is Image img) mi.Image = img;
            var v = value;
            mi.Click += (_, _) => { Selected = v; Picked?.Invoke(v); };
            menu.Items.Add(mi);
        }
        menu.MinimumSize = new Size(Width, 0);
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(this, new Point(0, Height + S(2)));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) OnClick(EventArgs.Empty);
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        Box(g, HoverFill);
        DrawText(g, Current, Font, Ui.Text, new Rectangle(S(10), 0, Width - S(34), Height));
        float cx = Width - S(15), cy = Height / 2f;
        using var pen = new Pen(Ui.Sub, Math.Max(1.2f, S(1.3f)));
        g.DrawLines(pen, [new PointF(cx - S(4), cy - S(2)), new PointF(cx, cy + S(2)), new PointF(cx + S(4), cy - S(2))]);
    }
}

// ======================================================================

internal sealed class HotkeyBox : UiControl
{
    private int _value;
    private bool _capturing;

    public bool Failed { get; set; }
    public event Action<int>? ValueChanged;

    public HotkeyBox()
    {
        Size = new Size(S(170), S(28));
        TabStop = true;
    }

    public int Value
    {
        get => _value;
        set { if (_value != value) { _value = value; Invalidate(); } }
    }

    protected override void OnClick(EventArgs e)
    {
        Focus();
        _capturing = true;
        Invalidate();
        base.OnClick(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        _capturing = false;
        base.OnLostFocus(e);
    }

    protected override bool IsInputKey(Keys keyData) => _capturing || base.IsInputKey(keyData);

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // yakalarken Alt'lı tuşlar ve Tab forma gitmesin
        if (_capturing)
        {
            OnKeyDown(new KeyEventArgs(keyData));
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!_capturing) { base.OnKeyDown(e); return; }
        e.Handled = true;
        e.SuppressKeyPress = true;
        var key = e.KeyCode;
        if (key is Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LWin or Keys.RWin) return;

        if (e.Modifiers == Keys.None && key == Keys.Escape)
        {
            _capturing = false;
            Invalidate();
            return;
        }
        if (e.Modifiers == Keys.None && key is Keys.Back or Keys.Delete)
        {
            Commit(0);
            return;
        }
        bool fkey = key is >= Keys.F1 and <= Keys.F24;
        if (e.Modifiers == Keys.None && !fkey) return; // tek harf kısayol olmasın
        Commit((int)(key | e.Modifiers));
    }

    private void Commit(int v)
    {
        _capturing = false;
        _value = v;
        Invalidate();
        ValueChanged?.Invoke(v);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        Box(g, _capturing ? Ui.Field : HoverFill, _capturing ? Ui.Accent : null);
        var tr = new Rectangle(S(10), 0, Width - S(20), Height);
        if (_capturing) DrawText(g, "Tuşlara bas...", Font, Ui.Sub, tr);
        else if (Failed && _value != 0) DrawText(g, Hotkeys.Text(_value) + " (kullanımda)", Font, Ui.Danger, tr);
        else DrawText(g, Hotkeys.Text(_value), Font, _value == 0 ? Ui.Faint : Ui.Text, tr);
    }
}

// ======================================================================

/// Çubuk rengi: ilki temanın rengi, sonra hazır renkler, en sonda serbest seçim.
/// Renk seçici: önce özel seçenekler (temanın rengi, ısıya göre, bileşene göre), sonra hazır renkler,
/// en sonda "+" (istediğin rengi seç). Değer: "" tema, "heat", "groups" ya da "#RRGGBB".
internal sealed class Swatches : UiControl
{
    private enum Kind { Theme, Heat, Groups, Color }

    private readonly List<(Kind kind, Color color)> _opts = [];
    private int _hover = -1;
    private string _value = "";
    public Color ThemeColor { get; set; } = Ui.On;
    public event Action<string>? Picked;

    public static readonly Color[] LightColors =
    [
        Color.FromArgb(255, 255, 255), Color.FromArgb(245, 234, 214), Color.FromArgb(240, 180, 84),
        Color.FromArgb(255, 132, 102), Color.FromArgb(112, 196, 255), Color.FromArgb(136, 222, 150),
        Color.FromArgb(196, 160, 255), Color.FromArgb(32, 32, 34),
    ];

    public static readonly Color[] DarkColors =
    [
        Color.FromArgb(0, 0, 0), Color.FromArgb(24, 24, 27), Color.FromArgb(14, 20, 34), Color.FromArgb(12, 28, 22),
        Color.FromArgb(36, 14, 22), Color.FromArgb(38, 28, 20), Color.FromArgb(236, 236, 236),
    ];

    public Swatches(bool heat = false, bool groups = false, Color[]? palette = null)
    {
        _opts.Add((Kind.Theme, default));
        if (heat) _opts.Add((Kind.Heat, default));
        if (groups) _opts.Add((Kind.Groups, default));
        foreach (var c in palette ?? Theme.Accents.Select(a => a.Color).ToArray()) _opts.Add((Kind.Color, c));
        Height = S(28);
        Width = Count * (D + Gap) + S(2);
    }

    private int Count => _opts.Count + 1;
    private int D => S(20);
    private int Gap => S(8);

    public string Value
    {
        get => _value;
        set { _value = value ?? ""; Invalidate(); }
    }

    private int SelectedIndex
    {
        get
        {
            for (int i = 0; i < _opts.Count; i++)
                if (ValueOf(i) == _value) return i;
            return Count - 1;
        }
    }

    private string ValueOf(int i) => _opts[i].kind switch
    {
        Kind.Theme => "",
        Kind.Heat => "heat",
        Kind.Groups => "groups",
        _ => Theme.ToHex(_opts[i].color),
    };

    private RectangleF Cell(int i) => new(S(3) + i * (D + Gap), (Height - D) / 2f, D, D);

    private int HitTest(Point p)
    {
        for (int i = 0; i < Count; i++)
            if (RectangleF.Inflate(Cell(i), Gap / 2f, S(4)).Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitTest(e.Location);
        if (h != _hover) { _hover = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; base.OnMouseLeave(e); }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        int i = HitTest(e.Location);
        if (i >= 0 && i < _opts.Count) Set(ValueOf(i));
        else if (i == Count - 1)
        {
            using var dlg = new ColorDialog { FullOpen = true, AnyColor = true };
            if (Theme.FromHex(_value) is Color c) dlg.Color = c;
            if (dlg.ShowDialog(FindForm()) == DialogResult.OK) Set(Theme.ToHex(dlg.Color));
        }
        base.OnMouseUp(e);
    }

    private void Set(string v)
    {
        _value = v;
        Invalidate();
        Picked?.Invoke(v);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        int sel = SelectedIndex;
        for (int i = 0; i < Count; i++)
        {
            var r = Cell(i);
            if (i == Count - 1)
            {
                bool custom = sel == Count - 1 && Theme.FromHex(_value) is not null;
                using var b = new SolidBrush(custom ? Theme.FromHex(_value)!.Value : Ui.Field);
                g.FillEllipse(b, r);
                if (!custom)
                {
                    using var pen = new Pen(Ui.Sub, Math.Max(1.2f, S(1.3f)));
                    float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, l = S(4);
                    g.DrawLine(pen, cx - l, cy, cx + l, cy);
                    g.DrawLine(pen, cx, cy - l, cx, cy + l);
                }
            }
            else
            {
                switch (_opts[i].kind)
                {
                    case Kind.Theme:
                    {
                        using var b = new SolidBrush(ThemeColor);
                        g.FillPie(b, r.X, r.Y, r.Width, r.Height, 135, 180);
                        using var b2 = new SolidBrush(Ui.Raised);
                        g.FillPie(b2, r.X, r.Y, r.Width, r.Height, 315, 180);
                        break;
                    }
                    case Kind.Heat:
                    {
                        using var lg = new LinearGradientBrush(RectangleF.Inflate(r, 1, 1), Color.White, Color.White, 45f)
                        {
                            InterpolationColors = new ColorBlend
                            {
                                Colors = [Color.FromArgb(108, 200, 124), Color.FromArgb(232, 184, 84), Color.FromArgb(236, 92, 78)],
                                Positions = [0f, 0.5f, 1f],
                            },
                        };
                        g.FillEllipse(lg, r);
                        break;
                    }
                    case Kind.Groups:
                    {
                        Color[] cs = [Color.FromArgb(104, 172, 255), Color.FromArgb(122, 214, 122), Color.FromArgb(255, 190, 92), Color.FromArgb(196, 152, 255)];
                        for (int q = 0; q < 4; q++)
                            using (var b = new SolidBrush(cs[q])) g.FillPie(b, r.X, r.Y, r.Width, r.Height, -90 + q * 90, 90);
                        break;
                    }
                    default:
                    {
                        using var b = new SolidBrush(_opts[i].color);
                        g.FillEllipse(b, r);
                        if (Math.Abs(_opts[i].color.GetBrightness() - Ui.Card.GetBrightness()) < 0.12f)
                            using (var edge = new Pen(Ui.Line)) g.DrawEllipse(edge, r);
                        break;
                    }
                }
            }

            if (i == sel || i == _hover)
            {
                using var pen = new Pen(i == sel ? Ui.Text : Ui.Faint, Math.Max(1.4f, S(1.5f)));
                g.DrawEllipse(pen, RectangleF.Inflate(r, S(3), S(3)));
            }
        }
    }
}

// ======================================================================

/// Arayüz vurgu rengi: ilki Windows'un kendi vurgu rengi.
/// Arayüz vurgu rengi: hazır renkler, Windows'un rengi ve "+" ile istenen renk.
internal sealed class AccentPicker : UiControl
{
    private string _value = "kehribar";
    private int _hover = -1;
    public event Action<string>? Picked;

    private int D => S(20);
    private int GapPx => S(9);
    private int Count => Ui.Accents.Length + 1;

    public AccentPicker()
    {
        Height = S(28);
        Width = Count * (D + GapPx) + S(4);
    }

    public string Value
    {
        get => _value;
        set { _value = value ?? ""; Invalidate(); }
    }

    private int SelectedIndex => _value.StartsWith('#') ? Count - 1 : Math.Max(0, Array.FindIndex(Ui.Accents, a => a.Id == _value));

    private RectangleF Cell(int i) => new(S(4) + i * (D + GapPx), (Height - D) / 2f, D, D);

    private int HitTest(Point p)
    {
        for (int i = 0; i < Count; i++)
            if (RectangleF.Inflate(Cell(i), GapPx / 2f, S(4)).Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitTest(e.Location);
        if (h != _hover) { _hover = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        int i = HitTest(e.Location);
        if (i >= 0 && i < Ui.Accents.Length) Set(Ui.Accents[i].Id);
        else if (i == Count - 1)
        {
            using var dlg = new ColorDialog { FullOpen = true, AnyColor = true, Color = Ui.Accent };
            if (dlg.ShowDialog(FindForm()) == DialogResult.OK) Set(Theme.ToHex(dlg.Color));
        }
        base.OnMouseUp(e);
    }

    private void Set(string v)
    {
        if (v == _value) return;
        _value = v;
        Invalidate();
        Picked?.Invoke(v);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        int sel = SelectedIndex;
        for (int i = 0; i < Count; i++)
        {
            var r = Cell(i);
            if (i < Ui.Accents.Length)
            {
                using (var b = new SolidBrush(Ui.AccentColor(Ui.Accents[i].Id))) g.FillEllipse(b, r);
                if (Ui.Accents[i].Id == "sistem")
                {
                    // Windows'un rengi olduğu belli olsun diye ortasında ince bir halka
                    using var ring = new Pen(Color.FromArgb(150, 255, 255, 255), Math.Max(1f, S(1.2f)));
                    g.DrawEllipse(ring, RectangleF.Inflate(r, -S(5), -S(5)));
                }
            }
            else
            {
                bool custom = _value.StartsWith('#') && Theme.FromHex(_value) is not null;
                using (var b = new SolidBrush(custom ? Theme.FromHex(_value)!.Value : Ui.Field)) g.FillEllipse(b, r);
                if (!custom)
                {
                    using var pen = new Pen(Ui.Sub, Math.Max(1.2f, S(1.3f)));
                    float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, l = S(4);
                    g.DrawLine(pen, cx - l, cy, cx + l, cy);
                    g.DrawLine(pen, cx, cy - l, cx, cy + l);
                }
            }
            if (i == sel || i == _hover)
            {
                using var pen = new Pen(i == sel ? Ui.Text : Ui.Faint, Math.Max(1.4f, S(1.5f)));
                g.DrawEllipse(pen, RectangleF.Inflate(r, S(3), S(3)));
            }
        }
    }
}

// ======================================================================

/// Küçük onay kutusu.
internal sealed class Check : UiControl
{
    private bool _on;
    private readonly Tween _anim;
    public event EventHandler? CheckedChanged;

    public Check()
    {
        _anim = new Tween(0, Invalidate);
        Size = new Size(S(22), S(22));
        TabStop = true;
    }

    public bool Checked
    {
        get => _on;
        set
        {
            if (_on == value) return;
            _on = value;
            if (CanAnimate) _anim.To(value ? 1 : 0, 200);
            else _anim.Snap(value ? 1 : 0);
        }
    }

    protected override void OnClick(EventArgs e)
    {
        Checked = !Checked;
        CheckedChanged?.Invoke(this, EventArgs.Empty);
        base.OnClick(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space) OnClick(EventArgs.Empty);
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        float d = S(16);
        DrawBox(g, new RectangleF((Width - d) / 2f, (Height - d) / 2f, d, d), _anim.Value, Hover, S(3), Math.Max(1.4f, S(1.6f)));
    }

    /// Onay kutusu: a=0 boş, a=1 dolu; dolgu ortadan büyür, işaret soldan sağa çizilir.
    internal static void DrawBox(Graphics g, RectangleF r, float a, bool hover, float corner, float penW)
    {
        float d = r.Width;
        if (a < 1)
        {
            if (hover) Fill(g, Ui.FieldHover, r, corner);
            Stroke(g, Color.FromArgb((int)(255 * (1 - a)), Ui.Sub), RectangleF.Inflate(r, -0.5f, -0.5f), corner);
        }
        if (a <= 0.01f) return;
        float sc = 0.7f + 0.3f * a;
        var fr = new RectangleF(r.X + d * (1 - sc) / 2, r.Y + d * (1 - sc) / 2, d * sc, d * sc);
        var col = hover ? Ui.Mix(Ui.Accent, Color.White, 0.1f) : Ui.Accent;
        Fill(g, Color.FromArgb((int)(255 * Math.Min(1, a * 1.4f)), col), fr, corner);

        float drawn = Math.Clamp((a - 0.3f) / 0.7f, 0, 1);
        if (drawn <= 0) return;
        PointF p0 = new(r.X + d * 0.24f, r.Y + d * 0.52f), p1 = new(r.X + d * 0.42f, r.Y + d * 0.70f),
                p2 = new(r.X + d * 0.77f, r.Y + d * 0.32f);
        float l1 = Dist(p0, p1), l2 = Dist(p1, p2), len = (l1 + l2) * drawn;
        using var pen = new Pen(Ui.AccentText, penW) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        if (len <= l1) g.DrawLine(pen, p0, Lerp(p0, p1, len / l1));
        else g.DrawLines(pen, [p0, p1, Lerp(p1, p2, (len - l1) / l2)]);
    }

    private static float Dist(PointF a, PointF b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    private static PointF Lerp(PointF a, PointF b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
}

// ======================================================================

/// Sadece ikondan oluşan küçük düğme.
internal sealed class IconButton : UiControl
{
    private readonly string _icon;
    private bool _disabled;

    public IconButton(string icon)
    {
        _icon = icon;
        Size = new Size(S(24), S(24));
    }

    public bool Disabled
    {
        get => _disabled;
        set { if (_disabled != value) { _disabled = value; Cursor = value ? Cursors.Default : Cursors.Hand; Invalidate(); } }
    }

    protected override void OnClick(EventArgs e)
    {
        if (!_disabled) base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (!_disabled && HoverT.Value > 0.01f) Fill(g, Ui.Mix(Ui.Card, Ui.FieldHover, HoverT.Value), r, S(4));
        float isz = S(14);
        Icons.Draw(g, _icon, new RectangleF((Width - isz) / 2f, (Height - isz) / 2f, isz, isz),
            _disabled ? Ui.Line : Hover ? Ui.Text : Ui.Sub, 2f);
    }
}

// ======================================================================

/// Pencerenin üstündeki sekmeler.
/// Pencerenin üst şeridi: solda uygulamanın işareti ve adı, ortada sekmeler, sağda canlı değerler.
internal sealed class TabBar : UiControl
{
    private readonly string[] _tabs;
    private int _sel, _hover = -1, _btnHover = -1, _btnPress = -1;
    private readonly Tween[] _btnT = new Tween[3];
    public event Action<int>? Picked;

    private readonly Tween _ix, _iw;
    private bool _indReady;
    private (string label, string value, Color color)[] _readouts = [];

    public TabBar(params string[] tabs)
    {
        _tabs = tabs.Select(Lang.L).ToArray();
        for (int i = 0; i < 3; i++) _btnT[i] = new Tween(0, Invalidate);
        _ix = new Tween(0, Invalidate, Motion.Standard);
        _iw = new Tween(0, Invalidate, Motion.Standard);
        Height = S(46);
        BackColor = Ui.Side;
        Font = Ui.Font(9.5f);
        Cursor = Cursors.Default;
    }

    /// Sağdaki canlı değerler (ör. CPU 64°). Değişince sadece o bölge yeniden çizilir.
    public void SetReadouts((string label, string value, Color color)[] items)
    {
        if (items.SequenceEqual(_readouts)) return;
        _readouts = items;
        Invalidate(new Rectangle(Width / 2, 0, Width / 2, Height));
    }

    public int SelectedIndex
    {
        get => _sel;
        set
        {
            if (_sel == value) return;
            _sel = value;
            MoveIndicator(IsHandleCreated && Visible);
            Invalidate();
        }
    }

    private void MoveIndicator(bool animate)
    {
        var r = TabRect(_sel);
        float x = r.X + S(12), w = r.Width - S(24);
        if (!animate || !_indReady)
        {
            _ix.Snap(x);
            _iw.Snap(w);
            _indReady = true;
        }
        else
        {
            _ix.To(x, 280);
            _iw.To(w, 280);
        }
    }

    // ekran (DPI) ya da yazı tipi değişince sekme yerleri değişir: çizgi bir sonraki çizimde yerine otursun
    protected override void OnDpiChangedAfterParent(EventArgs e) { _indReady = false; base.OnDpiChangedAfterParent(e); Invalidate(); }
    protected override void OnFontChanged(EventArgs e) { _indReady = false; base.OnFontChanged(e); Invalidate(); }

    // ---- pencere düğmeleri (küçült, büyüt/geri al, kapat) ----
    private int BtnW => S(46);
    private RectangleF BtnRect(int i) => new(Width - BtnW * (3 - i), 0, BtnW, Height);

    private int BtnAt(Point p)
    {
        for (int i = 0; i < 3; i++)
            if (BtnRect(i).Contains(p)) return i;
        return -1;
    }

    private bool Maximized => FindForm() is Form f && f.IsHandleCreated && Chrome.IsZoomed(f.Handle);

    protected override void WndProc(ref Message m)
    {
        // sekme ve düğme olmayan yerler pencerenin başlığı gibi davranır (sürükle, çift tıkla büyüt)
        if (m.Msg == Chrome.WM_NCHITTEST)
        {
            var pt = PointToClient(Chrome.ScreenPoint(m.LParam));
            bool top = pt.Y < S(5) && !Maximized;
            if (top || (HitTest(pt) < 0 && BtnAt(pt) < 0))
            {
                m.Result = Chrome.HTTRANSPARENT;
                return;
            }
        }
        base.WndProc(ref m);
    }

    private void SetBtnHover(int i)
    {
        if (i == _btnHover) return;
        if (_btnHover >= 0) _btnT[_btnHover].To(0, 160);
        _btnHover = i;
        if (i >= 0) _btnT[i].To(1, 90);
    }

    private int BrandW => S(16) + S(20) + S(8) + TextRenderer.MeasureText("ShowMyTemps", Ui.Font(9.5f, true)).Width + S(22);

    private Rectangle TabRect(int i)
    {
        int x = BrandW;
        for (int j = 0; j < i; j++) x += TextRenderer.MeasureText(_tabs[j], Font).Width + S(24);
        return new Rectangle(x, 0, TextRenderer.MeasureText(_tabs[i], Font).Width + S(24), Height);
    }

    private int HitTest(Point p)
    {
        for (int i = 0; i < _tabs.Length; i++)
            if (TabRect(i).Contains(p)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitTest(e.Location);
        if (h != _hover) { _hover = h; Invalidate(); }
        SetBtnHover(BtnAt(e.Location));
        Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; SetBtnHover(-1); _btnPress = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { _btnPress = BtnAt(e.Location); Invalidate(); }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        int b = BtnAt(e.Location);
        int pressed = _btnPress;
        _btnPress = -1;
        Invalidate();
        if (e.Button == MouseButtons.Left && b >= 0 && b == pressed && FindForm() is Form f)
        {
            SetBtnHover(-1);
            if (b == 0) f.WindowState = FormWindowState.Minimized;
            else if (b == 1) f.WindowState = Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
            else f.Close();
            return;
        }
        int i = HitTest(e.Location);
        if (i >= 0 && i != _sel)
        {
            SelectedIndex = i;
            Picked?.Invoke(i);
        }
        base.OnMouseUp(e);
    }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Side);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(Ui.Line)) g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        if (!_indReady) MoveIndicator(false);

        // işaret + ad
        float m = S(20);
        Brand.DrawMark(g, new RectangleF(S(16), (Height - m) / 2f, m, m));
        var nameFont = Ui.Font(9.5f, true);
        TextRenderer.DrawText(g, "ShowMyTemps", nameFont, new Rectangle(S(16) + (int)m + S(8), 0, S(200), Height), Ui.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        using (var sep = new Pen(Ui.Line))
            g.DrawLine(sep, BrandW - S(11), Height * 0.3f, BrandW - S(11), Height * 0.7f);

        for (int i = 0; i < _tabs.Length; i++)
        {
            var r = TabRect(i);
            bool sel = i == _sel;
            TextRenderer.DrawText(g, _tabs[i], Font, r, sel || i == _hover ? Ui.Text : Ui.Sub,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
        using (var b = new SolidBrush(Ui.Accent))
        using (var p = Renderer.Rounded(new RectangleF(_ix.Value, Height - S(3), Math.Max(S(4), _iw.Value), S(3)), S(1.5f)))
            g.FillPath(b, p);

        // pencere düğmeleri
        float kk = DeviceDpi / 96f * Ui.Scale;
        var glyphs = new[] { Chrome.Glyph.Minimize, Maximized ? Chrome.Glyph.Restore : Chrome.Glyph.Maximize, Chrome.Glyph.Close };
        for (int i = 0; i < 3; i++)
            Chrome.DrawButton(g, glyphs[i], BtnRect(i), _btnT[i].Value, _btnPress == i, kk, Ui.Text, Ui.FieldHover);

        // canlı değerler (sağa yaslı): küçük etiket + değer
        if (_readouts.Length > 0)
        {
            var lf = Ui.Font(8.25f);
            var vf = Ui.Font(9.25f, true);
            const TextFormatFlags fl = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;
            int x = Width - BtnW * 3 - S(10);
            int tabsEnd = TabRect(_tabs.Length - 1).Right + S(12);
            for (int i = _readouts.Length - 1; i >= 0; i--)
            {
                var (label, value, color) = _readouts[i];
                int vw = TextRenderer.MeasureText(value, vf, Size.Empty, fl).Width;
                int lw = TextRenderer.MeasureText(label, lf, Size.Empty, fl).Width;
                int left = x - vw - S(5) - lw;
                if (left < tabsEnd) break;
                TextRenderer.DrawText(g, value, vf, new Rectangle(x - vw, 0, vw, Height), color, fl);
                TextRenderer.DrawText(g, label, lf, new Rectangle(left, 1, lw, Height), Ui.Faint, fl);
                x = left - S(16);
            }
        }
    }
}

// ======================================================================

/// Katlanır bölüm başlığı: büyük harfli küçük başlık, sağda dönen ok. Tıklayınca açılır/kapanır.
internal sealed class FoldHeader : UiControl
{
    private bool _open;
    private readonly Tween _rot;
    private readonly string? _icon;
    public event Action<bool>? Toggled;

    public FoldHeader(string text, bool open, string? icon = null)
    {
        Text = Lang.L(text);
        _icon = icon;
        _open = open;
        _rot = new Tween(open ? 1 : 0, Invalidate, Motion.Standard);
        Height = S(46);
        Font = Ui.Font(8.25f, true);
    }

    public bool Expanded
    {
        get => _open;
        set
        {
            if (_open == value) return;
            _open = value;
            if (CanAnimate) _rot.To(value ? 1 : 0, 240);
            else _rot.Snap(value ? 1 : 0);
        }
    }

    protected override void OnClick(EventArgs e)
    {
        Expanded = !Expanded;
        Toggled?.Invoke(_open);
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        float h = HoverT.Value;
        var color = Ui.Mix(Ui.Sub, Ui.Text, Math.Max(h, _rot.Value * 0.35f));
        int ty = Height - S(22);
        int tx = S(2);
        if (_icon != null)
        {
            Icons.Draw(g, _icon, new RectangleF(S(1), ty + S(9), S(15), S(15)), Ui.Mix(color, Ui.Accent, _rot.Value * 0.85f), 2.1f);
            tx = S(25);
        }
        Ui.DrawSpaced(g, Text, Font, color, tx, ty, S(1.1f));

        // sağda ok: kapalıyken aşağı bakar, açılınca yukarı döner
        float cx = Width - S(12), cy = ty + S(15);
        using var pen = new Pen(color, Math.Max(1.3f, S(1.5f))) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(180 * _rot.Value);
        g.DrawLines(pen, [new PointF(-S(4), -S(2)), new PointF(0, S(2)), new PointF(S(4), -S(2))]);
        g.Restore(st);
    }
}

// ======================================================================

/// Tek satırlık yazı kutusu (etiket adları gibi). Gerçek bir TextBox'ı kendi çizdiği kutunun içinde taşır.
internal sealed class TextField : UiControl
{
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

    private readonly TextBox _box;
    private readonly string _placeholder;
    private bool _syncing;
    public event Action<string>? Changed;

    public TextField(string placeholder, int maxLength = 14)
    {
        _placeholder = placeholder;
        _box = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Ui.Field,
            ForeColor = Ui.Text,
            Font = Ui.Font(9f),
            MaxLength = maxLength,
        };
        Controls.Add(_box);
        Size = new Size(S(132), S(28));
        Cursor = Cursors.IBeam;
        _box.TextChanged += (_, _) => { if (!_syncing) Changed?.Invoke(_box.Text); };
        _box.GotFocus += (_, _) => Invalidate();
        _box.LostFocus += (_, _) => Invalidate();
    }

    public bool Editing => _box.Focused;

    public string Value
    {
        get => _box.Text;
        set
        {
            value ??= "";
            if (_box.Text == value || _box.Focused) return;
            _syncing = true;
            _box.Text = value;
            _syncing = false;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { SendMessage(_box.Handle, 0x1501 /* EM_SETCUEBANNER */, 1, _placeholder); } catch { }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_box == null) return;
        _box.SetBounds(S(9), (Height - _box.PreferredHeight) / 2 + 1, Width - S(18), _box.PreferredHeight);
    }

    protected override void OnClick(EventArgs e) { _box.Focus(); base.OnClick(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        Box(g, Ui.Field, _box.Focused ? Ui.Accent : Hover ? Ui.Sub : null);
    }
}
