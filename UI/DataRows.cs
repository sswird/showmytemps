using System.Drawing.Drawing2D;

namespace ShowMyTemps.UI;

/// Veriler sekmesinde bir bileşen grubu, tek pencerede: üstte başlık ("İŞLEMCİ 3/4", Özel düzende
/// grubu taşıyan oklar), altında kart içinde değer satırları: ad ... [biçim ▾] [↑] [↓] [✓].
/// Satırın herhangi bir yerine tıklamak değeri açıp kapatır. Satırların ayrı pencereleri yok
/// (her pencere tutamacı pahalı), sayfa bu yüzden hızlı açılır.
internal sealed class ItemGroup : UiControl
{
    private const int PStyle = 0, PUp = 1, PDown = 2, PCheck = 3, PRow = 4, Head = -1, Nowhere = -2;

    private readonly string _title;
    private readonly int _n;
    private readonly string[] _names;
    private readonly bool[] _on, _hidden;
    private readonly int[] _style;
    private readonly Tween[] _check, _rowHot, _partHot;
    private readonly Tween _headUp, _headDown, _swap;
    private bool _advanced, _canUp, _canDown;
    private string _count = "";
    private int _hoverRow = -1, _swapA = -1, _swapB = -1;
    private (int Row, int Part) _hover = (Nowhere, 0), _press = (Nowhere, 0);

    /// Satır, yeni durum.
    public event Action<int, bool>? Toggled;
    /// Satır, biçim.
    public event Action<int, int>? StylePicked;
    /// Satır, yön (-1 yukarı, +1 aşağı). Satırlar burada zaten yer değiştirmiştir.
    public event Action<int, int>? ItemMoved;
    /// Yön (-1 yukarı, +1 aşağı).
    public event Action<int>? GroupMoved;

    public ItemGroup(string title, int rows)
    {
        _title = title;
        _n = rows;
        _names = new string[rows];
        Array.Fill(_names, "");
        _on = new bool[rows];
        _hidden = new bool[rows];
        _style = new int[rows];
        _check = new Tween[rows];
        _rowHot = new Tween[rows];
        _partHot = new Tween[rows * 4];
        for (int i = 0; i < rows; i++)
        {
            _check[i] = new Tween(0, Invalidate);
            _rowHot[i] = new Tween(0, Invalidate);
        }
        for (int i = 0; i < _partHot.Length; i++) _partHot[i] = new Tween(0, Invalidate);
        _headUp = new Tween(0, Invalidate);
        _headDown = new Tween(0, Invalidate);
        _swap = new Tween(1, Invalidate, Motion.Standard);
        Cursor = Cursors.Default;
        Height = CalcHeight();
    }

    // ================= durum =================

    public void SetRow(int i, string name, bool on, int style, bool hidden)
    {
        if (i < 0 || i >= _n) return;
        name = Lang.L(name);
        bool relayout = _hidden[i] != hidden;
        bool repaint = relayout || _names[i] != name || _style[i] != style;
        _names[i] = name;
        _style[i] = style;
        _hidden[i] = hidden;
        if (_on[i] != on)
        {
            _on[i] = on;
            if (CanAnimate) _check[i].To(on ? 1 : 0, 200);
            else _check[i].Snap(on ? 1 : 0);
        }
        if (relayout)
        {
            int h = CalcHeight();
            if (Height != h) Height = h;
        }
        if (repaint) Invalidate();
    }

    /// advanced: Özel düzen (biçim ve sıra seçilebilir, grup taşınabilir).
    public void SetGroup(string count, bool advanced, bool canUp, bool canDown)
    {
        if (_count == count && _advanced == advanced && _canUp == canUp && _canDown == canDown) return;
        bool mode = _advanced != advanced;
        _count = count;
        _advanced = advanced;
        _canUp = canUp;
        _canDown = canDown;
        if (mode || !Usable(_hover)) SetHover((Nowhere, 0));
        Invalidate();
    }

    // ================= yerleşim =================

    private int HeaderH => S(46);
    private int Pad => S(8);
    private int RowH => S(36);
    private int PadX => S(14);

    private int VisibleRows()
    {
        int c = 0;
        foreach (bool h in _hidden) if (!h) c++;
        return c;
    }

    private int CalcHeight()
    {
        int v = VisibleRows();
        return HeaderH + (v > 0 ? Pad * 2 + v * RowH : 0);
    }

    private int RowTop(int i)
    {
        int y = HeaderH + Pad;
        for (int k = 0; k < i; k++) if (!_hidden[k]) y += RowH;
        return y;
    }

    private Rectangle RowRect(int i) => _hidden[i] ? Rectangle.Empty : new Rectangle(1, RowTop(i), Width - 2, RowH);

    private Rectangle PartIn(Rectangle r, int p)
    {
        int cy = r.Y + r.Height / 2, box = S(22), btn = S(24), sw = S(96), sh = S(26);
        int checkX = r.Right - PadX - box;
        if (p == PCheck) return new Rectangle(checkX, cy - box / 2, box, box);
        if (!_advanced) return Rectangle.Empty;
        int downX = checkX - S(8) - btn, upX = downX - btn;
        return p switch
        {
            PUp => new Rectangle(upX, cy - btn / 2, btn, btn),
            PDown => new Rectangle(downX, cy - btn / 2, btn, btn),
            PStyle => new Rectangle(upX - S(6) - sw, cy - sh / 2, sw, sh),
            _ => Rectangle.Empty,
        };
    }

    private Rectangle HeadBtn(int k)
    {
        int b = S(24);
        return new Rectangle(Width - S(4) - b * (2 - k), HeaderH - S(15) - b / 2, b, b);
    }

    // ================= fare =================

    private (int Row, int Part) Hit(Point pt)
    {
        if (pt.Y < HeaderH)
        {
            if (_advanced)
                for (int k = 0; k < 2; k++)
                    if (Rectangle.Inflate(HeadBtn(k), S(2), S(4)).Contains(pt)) return (Head, k);
            return (Nowhere, 0);
        }
        for (int i = 0; i < _n; i++)
        {
            var r = RowRect(i);
            if (r.IsEmpty || !r.Contains(pt)) continue;
            for (int p = 0; p < 4; p++)
            {
                var pr = PartIn(r, p);
                if (!pr.IsEmpty && pt.X >= pr.Left - S(2) && pt.X < pr.Right + S(2)) return (i, p);
            }
            return (i, PRow);
        }
        return (Nowhere, 0);
    }

    private bool Usable((int Row, int Part) h)
    {
        if (h.Row == Head) return _advanced && (h.Part == 0 ? _canUp : _canDown);
        if (h.Row < 0) return false;
        return h.Part switch
        {
            PUp => _advanced && h.Row > 0,
            PDown => _advanced && h.Row < _n - 1,
            PStyle => _advanced,
            _ => true,
        };
    }

    private Tween? TweenOf((int Row, int Part) h) =>
        h.Row == Head ? (h.Part == 0 ? _headUp : _headDown) :
        h.Row >= 0 && h.Part < 4 ? _partHot[h.Row * 4 + h.Part] : null;

    private void SetHover((int Row, int Part) h)
    {
        int row = h.Row >= 0 ? h.Row : -1;
        if (row != _hoverRow)
        {
            if (_hoverRow >= 0) _rowHot[_hoverRow].To(0, 160);
            _hoverRow = row;
            if (row >= 0) _rowHot[row].To(1, 90);
        }
        var part = h.Part != PRow && Usable(h) ? h : (Nowhere, 0);
        if (part != _hover)
        {
            TweenOf(_hover)?.To(0, 150);
            _hover = part;
            TweenOf(part)?.To(1, 90);
        }
        bool hand = h.Row >= 0 ? h.Part == PRow || Usable(h) : Usable(h);
        Cursor = hand ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        SetHover(Hit(e.Location));
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        SetHover((Nowhere, 0));
        _press = (Nowhere, 0);
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            var h = Hit(e.Location);
            _press = h.Row != Nowhere && (h.Part == PRow || Usable(h)) ? h : (Nowhere, 0);
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var h = Hit(e.Location);
        bool click = e.Button == MouseButtons.Left && h.Row != Nowhere && h == _press;
        _press = (Nowhere, 0);
        Invalidate();
        if (click) Activate(h);
        base.OnMouseUp(e);
    }

    private void Activate((int Row, int Part) h)
    {
        if (h.Row == Head)
        {
            GroupMoved?.Invoke(h.Part == 0 ? -1 : 1);
            return;
        }
        int i = h.Row;
        switch (h.Part)
        {
            case PRow or PCheck:
                bool on = !_on[i];
                _on[i] = on;
                _check[i].To(on ? 1 : 0, 200);
                Toggled?.Invoke(i, on);
                break;
            case PUp:
                SwapRows(i, i - 1);
                ItemMoved?.Invoke(i, -1);
                break;
            case PDown:
                SwapRows(i, i + 1);
                ItemMoved?.Invoke(i, 1);
                break;
            case PStyle:
                OpenMenu(i);
                break;
        }
    }

    /// İki satır yer değiştirir; görünüşte birbirlerinin üstünden kayarak yeni yerlerine geçerler.
    private void SwapRows(int a, int b)
    {
        (_names[a], _names[b]) = (_names[b], _names[a]);
        (_on[a], _on[b]) = (_on[b], _on[a]);
        (_style[a], _style[b]) = (_style[b], _style[a]);
        (_check[a], _check[b]) = (_check[b], _check[a]);
        (_hidden[a], _hidden[b]) = (_hidden[b], _hidden[a]);
        if (CanAnimate)
        {
            _swapA = a;
            _swapB = b;
            _swap.Snap(0);
            _swap.To(1, 260, () => { _swapA = _swapB = -1; Invalidate(); });
        }
        Invalidate();
    }

    private void OpenMenu(int i)
    {
        var menu = DarkMenu.Create();
        for (int k = 0; k < Layouts.Styles.Length; k++)
        {
            int v = k;
            var mi = new ToolStripMenuItem(Lang.L(Layouts.Styles[k])) { Checked = k == _style[i] };
            mi.Click += (_, _) =>
            {
                _style[i] = v;
                Invalidate();
                StylePicked?.Invoke(i, v);
            };
            menu.Items.Add(mi);
        }
        var r = PartIn(RowRect(i), PStyle);
        menu.MinimumSize = new Size(r.Width, 0);
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(this, new Point(r.X, r.Bottom + S(2)));
    }

    // ================= çizim =================

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        int ty = HeaderH - S(22);
        float end = Ui.DrawSpaced(g, _title, Ui.Font(8.25f, true), Ui.Sub, S(2), ty, S(1.1f));
        if (_count.Length > 0)
            TextRenderer.DrawText(g, _count, Ui.Font(8.25f), new Point((int)end + S(7), ty), Ui.Faint,
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        if (_advanced)
        {
            DrawHeadArrow(g, 0);
            DrawHeadArrow(g, 1);
        }
        if (VisibleRows() == 0) return;

        var card = new RectangleF(0.5f, HeaderH + 0.5f, Width - 1.5f, Height - HeaderH - 1.5f);
        using (var path = Ui.Round(card, Pad))
        {
            using (var b = new SolidBrush(Ui.Card)) g.FillPath(b, path);
            using (var pen = new Pen(Ui.Mix(Ui.Line, Ui.Card, Ui.IsLight ? 0f : 0.35f))) g.DrawPath(pen, path);
        }

        // satır aralarındaki çizgiler yerinde durur; kayan satırlar üstlerinden geçer
        int last = Array.FindLastIndex(_hidden, h => !h);
        using (var line = new Pen(Ui.Mix(Ui.Line, Ui.Card, 0.25f)))
            for (int i = 0; i < _n; i++)
            {
                if (_hidden[i] || i == last) continue;
                var r = RowRect(i);
                g.DrawLine(line, r.X + PadX, r.Bottom - 1, r.Right - 1, r.Bottom - 1);
            }

        var state = g.Save();
        g.SetClip(new Rectangle(1, HeaderH + 1, Width - 2, Height - HeaderH - 2));
        bool swapping = _swapA >= 0 && _swap.Value < 1;
        for (int i = 0; i < _n; i++)
        {
            if (_hidden[i] || (swapping && (i == _swapA || i == _swapB))) continue;
            var r = RowRect(i);
            if (e.ClipRectangle.IntersectsWith(r)) PaintRow(g, i, r, false);
        }
        if (swapping)
        {
            float t = _swap.Value;
            foreach (var (i, j) in new[] { (_swapA, _swapB), (_swapB, _swapA) })
            {
                var r = RowRect(i);
                if (r.IsEmpty) continue;
                int from = RowTop(j);
                r.Y = (int)MathF.Round(from + (r.Y - from) * t);
                PaintRow(g, i, r, true);
            }
        }
        g.Restore(state);
    }

    private void PaintRow(Graphics g, int i, Rectangle r, bool lifted)
    {
        var bg = new RectangleF(r.X + S(4), r.Y + S(1), r.Width - S(8), r.Height - S(2));
        float rh = _rowHot[i].Value;
        if (lifted) Fill(g, Ui.Mix(Ui.Card, Ui.FieldHover, 0.55f), bg, S(5));
        else if (rh > 0.01f) Fill(g, Color.FromArgb((int)(110 * rh), Ui.FieldHover), bg, S(5));

        var cr = PartIn(r, PCheck);
        int textRight = (_advanced ? PartIn(r, PStyle).Left : cr.Left) - S(12);
        TextRenderer.DrawText(g, _names[i], Ui.Font(9.25f),
            new Rectangle(r.X + PadX, r.Y, Math.Max(0, textRight - r.X - PadX), r.Height), Ui.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);

        if (_advanced)
        {
            var sr = PartIn(r, PStyle);
            var rf = new RectangleF(sr.X + 0.5f, sr.Y + 0.5f, sr.Width - 1, sr.Height - 1);
            var fill = _press == (i, PStyle) ? Ui.Mix(Ui.Field, Ui.Bg, 0.4f) : Ui.Mix(Ui.Field, Ui.FieldHover, _partHot[i * 4 + PStyle].Value);
            Fill(g, fill, rf, S(4));
            Stroke(g, Ui.Line, rf, S(4));
            TextRenderer.DrawText(g, Lang.L(Layouts.Styles[Math.Clamp(_style[i], 0, Layouts.Styles.Length - 1)]), Font,
                new Rectangle(sr.X + S(10), sr.Y, sr.Width - S(30), sr.Height), Ui.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            float cx = sr.Right - S(14), cy = sr.Y + sr.Height / 2f;
            using (var pen = new Pen(Ui.Sub, Math.Max(1.2f, S(1.3f))) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, [new PointF(cx - S(4), cy - S(2)), new PointF(cx, cy + S(2)), new PointF(cx + S(4), cy - S(2))]);
            DrawArrow(g, i, PUp, PartIn(r, PUp), "arrow-up");
            DrawArrow(g, i, PDown, PartIn(r, PDown), "arrow-down");
        }
        float d = S(16);
        Check.DrawBox(g, new RectangleF(cr.X + (cr.Width - d) / 2f, cr.Y + (cr.Height - d) / 2f, d, d),
            _check[i].Value, _hoverRow == i && !lifted, S(3), Math.Max(1.4f, S(1.6f)));
    }

    private void DrawArrow(Graphics g, int i, int p, Rectangle r, string icon)
    {
        bool ok = Usable((i, p));
        float h = ok ? _partHot[i * 4 + p].Value : 0;
        if (h > 0.01f)
            Fill(g, _press == (i, p) ? Ui.Mix(Ui.Card, Ui.Bg, 0.5f) : Ui.Mix(Ui.Card, Ui.FieldHover, h),
                new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), S(4));
        float isz = S(14);
        Icons.Draw(g, icon, new RectangleF(r.X + (r.Width - isz) / 2f, r.Y + (r.Height - isz) / 2f, isz, isz),
            ok ? Ui.Mix(Ui.Sub, Ui.Text, h) : Ui.Line, 2f);
    }

    private void DrawHeadArrow(Graphics g, int k)
    {
        var r = HeadBtn(k);
        bool ok = Usable((Head, k));
        float h = ok ? (k == 0 ? _headUp : _headDown).Value : 0;
        if (h > 0.01f)
            Fill(g, _press == (Head, k) ? Ui.Mix(Ui.Bg, Ui.Field, 0.6f) : Ui.Mix(Ui.Bg, Ui.FieldHover, h),
                new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), S(4));
        float isz = S(13);
        Icons.Draw(g, k == 0 ? "arrow-up" : "arrow-down",
            new RectangleF(r.X + (r.Width - isz) / 2f, r.Y + (r.Height - isz) / 2f, isz, isz),
            ok ? Ui.Mix(Ui.Faint, Ui.Text, h) : Color.FromArgb(110, Ui.Line), 2f);
    }
}
