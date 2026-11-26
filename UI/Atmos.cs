namespace ShowMyTemps.UI;

/// Kendi çizen kontrollerin zemini: kart içindeyse kart rengi, sayfadaysa sayfa rengi.
internal static class Atmos
{
    public static void Paint(Graphics g, Control c)
    {
        if (c is Card)
        {
            g.Clear(Ui.Bg);
            return;
        }
        for (var p = c.Parent; p != null; p = p.Parent)
        {
            if (p is Card) { g.Clear(Ui.Card); return; }
            if (p is Page) { g.Clear(Ui.Bg); return; }
        }
        g.Clear(c.BackColor);
    }
}
