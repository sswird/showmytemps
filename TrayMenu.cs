using System.Globalization;
using ShowMyTemps.UI;

namespace ShowMyTemps;

internal sealed class TrayMenu : IDisposable
{
    private readonly App _app;
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;
    private readonly Icon _ico;

    private readonly ToolStripMenuItem _open, _show, _lock, _themes, _layout;
    private string _tip = "";

    public bool MenuOpen => _menu.Visible;

    public TrayMenu(App app)
    {
        _app = app;
        _menu = DarkMenu.Create();

        _open = Item("ShowMyTemps'i aç", () => _app.ShowMain());
        _open.Font = Ui.Font(9f, true);
        _show = Item("Overlay'i gizle", () => _app.ToggleOverlay());
        _lock = Item("Taşımaya izin ver", () => _app.ToggleLock());

        _themes = DarkMenu.Sub(_menu, "Tema");
        foreach (var t in Theme.All)
        {
            var mi = Item(t.Name, () => _app.ApplyTheme(t));
            mi.Tag = t.Id;
            _themes.DropDownItems.Add(mi);
        }

        _layout = DarkMenu.Sub(_menu, "Düzen");
        foreach (int i in Layouts.MenuOrder)
        {
            int idx = i;
            var mi = Item(Layouts.All[i].Name, () => _app.SetLayout(idx));
            mi.Tag = idx;
            _layout.DropDownItems.Add(mi);
        }

        _menu.Items.AddRange(
        [
            _open,
            new ToolStripSeparator(),
            _show, _lock, _themes, _layout,
            new ToolStripSeparator(),
            Item("Çıkış", () => _app.Exit()),
        ]);
        _menu.Opening += (_, _) => Sync();

        _ico = AppIcon.Load(32);
        _icon = new NotifyIcon
        {
            Icon = _ico,
            Text = "ShowMyTemps",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _app.ShowMain(); };
    }

    public void ShowAt(Point p) => _menu.Show(p);

    public void Balloon(string title, string text) =>
        _icon.ShowBalloonTip(4000, title, text, ToolTipIcon.None);

    public void UpdateTooltip(Snapshot s)
    {
        if (!s.Ready) return;
        var tr = Ui.Tr;
        string T(float? v) => v is float x ? x.ToString("0", tr) + "°C" : "-";
        string P(float? v) => v is float x ? "%" + x.ToString("0", tr) : "-";
        string tip = $"CPU {T(s.CpuTemp)}, {P(s.CpuLoad)}\nGPU {T(s.GpuTemp)}, {P(s.GpuLoad)}\nRAM {P(s.RamLoad)}";
        if (tip == _tip) return;
        _tip = tip;
        _icon.Text = tip.Length > 127 ? tip[..127] : tip;
    }

    private void Sync()
    {
        var st = _app.St;
        Retranslate(_menu.Items);
        _themes.Text = Lang.L("Tema");
        _layout.Text = Lang.L("Düzen");
        _show.Text = Lang.L(_app.Overlay.IsShown ? "Overlay'i gizle" : "Overlay'i göster");
        _show.ShortcutKeyDisplayString = Hotkeys.Text(st.HkToggle, "");
        _lock.Checked = !st.Locked;
        _lock.ShortcutKeyDisplayString = Hotkeys.Text(st.HkLock, "");
        foreach (ToolStripMenuItem mi in _themes.DropDownItems) mi.Checked = (string?)mi.Tag == st.Theme;
        foreach (ToolStripMenuItem mi in _layout.DropDownItems) mi.Checked = mi.Tag is int i && i == st.Layout;
    }

    // menü metinlerinin Türkçe kaynakları: menü her açıldığında seçili dile çevrilir
    private static readonly Dictionary<ToolStripItem, string> Source = [];

    private static ToolStripMenuItem Item(string text, Action onClick)
    {
        var mi = new ToolStripMenuItem(Lang.L(text));
        Source[mi] = text;
        mi.Click += (_, _) => onClick();
        return mi;
    }

    private static void Retranslate(ToolStripItemCollection items)
    {
        foreach (ToolStripItem it in items)
        {
            if (Source.TryGetValue(it, out var src)) it.Text = Lang.L(src);
            if (it is ToolStripMenuItem mi && mi.HasDropDownItems) Retranslate(mi.DropDownItems);
        }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        _ico.Dispose();
    }
}

internal static class Hotkeys
{
    public static string Text(int value, string none = "Yok")
    {
        if (value == 0) return none;
        var k = (Keys)value;
        var parts = new List<string>(4);
        if (k.HasFlag(Keys.Control)) parts.Add("Ctrl");
        if (k.HasFlag(Keys.Shift)) parts.Add("Shift");
        if (k.HasFlag(Keys.Alt)) parts.Add("Alt");
        parts.Add(KeyName(k & Keys.KeyCode));
        return string.Join("+", parts);
    }

    private static string KeyName(Keys key) => key switch
    {
        >= Keys.D0 and <= Keys.D9 => ((char)('0' + (key - Keys.D0))).ToString(),
        >= Keys.NumPad0 and <= Keys.NumPad9 => "Num" + (key - Keys.NumPad0),
        Keys.Oemcomma => ",",
        Keys.OemPeriod => ".",
        Keys.OemMinus => "-",
        Keys.Oemplus => "+",
        Keys.Next => "PageDown",
        Keys.Prior => "PageUp",
        Keys.Return => "Enter",
        Keys.Back => "Backspace",
        _ => key.ToString(),
    };
}

internal static class AppIcon
{
    public static Icon Load(int size)
    {
        var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("app.ico");
        if (stream != null)
        {
            using (stream) return new Icon(stream, new Size(size, size));
        }
        return (Icon)SystemIcons.Application.Clone();
    }
}
