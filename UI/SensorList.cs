using System.Globalization;
using LibreHardwareMonitor.Hardware;

namespace ShowMyTemps.UI;

/// "Sensörler" sayfası: kütüphanenin okuduğu her sensör, donanıma göre gruplu; değer / min / maks.
internal sealed class SensorList : UiControl
{
    private static readonly NumberFormatInfo Inv = Ui.Tr; // Türkçe: 1,234 V

    private readonly App _app;
    private SensorRow[] _rows = [];
    private readonly List<(bool header, int index, string group, HardwareType type)> _lines = [];
    private int _filter;

    /// Filtre sekmeleri: Tümü, Sıcaklık, Yük, Saat, Güç, Fan, Voltaj.
    public static readonly string[] Filters = ["Tümü", "Sıcaklık", "Yük", "Saat", "Güç", "Fan", "Voltaj"];

    public SensorList(App app)
    {
        _app = app;
        Cursor = Cursors.Default;
        Height = S(80);
    }

    private int RowH => S(26);
    private int HeadH => S(40);

    public int Filter
    {
        get => _filter;
        set { _filter = value; Rebuild(); }
    }

    public void Update(SensorRow[]? rows)
    {
        if (rows == null) return;
        bool shapeChanged = rows.Length != _rows.Length;
        _rows = rows;
        if (shapeChanged || _lines.Count == 0) Rebuild();
        else Invalidate();
    }

    private bool Pass(SensorType t) => _filter switch
    {
        1 => t == SensorType.Temperature,
        2 => t is SensorType.Load or SensorType.Control or SensorType.Level,
        3 => t is SensorType.Clock or SensorType.Frequency,
        4 => t is SensorType.Power or SensorType.Energy or SensorType.Current,
        5 => t == SensorType.Fan,
        6 => t == SensorType.Voltage,
        _ => true,
    };

    private void Rebuild()
    {
        _lines.Clear();
        string? group = null;
        for (int i = 0; i < _rows.Length; i++)
        {
            var r = _rows[i];
            if (!Pass(r.Type)) continue;
            if (r.Hardware != group)
            {
                group = r.Hardware;
                _lines.Add((true, i, group, r.HwType));
            }
            _lines.Add((false, i, group, r.HwType));
        }
        int h = S(8);
        foreach (var l in _lines) h += l.header ? HeadH : RowH;
        h = Math.Max(h, S(80));
        if (Height != h) Height = h;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Begin(e);
        if (_rows.Length == 0)
        {
            TextRenderer.DrawText(g, Lang.L("Sensörler okunuyor…"), Ui.Font(9f), new Point(S(4), S(20)), Ui.Faint, TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping);
            return;
        }
        if (_lines.Count == 0)
        {
            TextRenderer.DrawText(g, Lang.L("Bu filtrede sensör yok"), Ui.Font(9f), new Point(S(4), S(20)), Ui.Faint, TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping);
            return;
        }

        int colMax = Width - S(12), colMin = colMax - S(78), colVal = colMin - S(84);
        var clip = e.ClipRectangle;
        int y = 0;
        bool zebra = false;
        foreach (var (header, index, group, type) in _lines)
        {
            int lh = header ? HeadH : RowH;
            if (y + lh < clip.Top) { y += lh; zebra = !header && !zebra; continue; }
            if (y > clip.Bottom) break;

            if (header)
            {
                zebra = false;
                int iy = y + S(16);
                TextRenderer.DrawText(g, Lang.L(group), Ui.Font(9.25f, true), new Rectangle(S(4), iy - S(1), colVal - S(90), S(20)),
                    Ui.Text, TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                var hf = Ui.Font(8f);
                TextRenderer.DrawText(g, Lang.L("Değer"), hf, new Rectangle(colVal - S(80), iy + S(1), S(80), S(16)), Ui.Sub, TextFormatFlags.Right | TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping);
                TextRenderer.DrawText(g, Lang.L("Min"), hf, new Rectangle(colMin - S(70), iy + S(1), S(70), S(16)), Ui.Sub, TextFormatFlags.Right | TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping);
                TextRenderer.DrawText(g, Lang.L("Maks"), hf, new Rectangle(colMax - S(70), iy + S(1), S(70), S(16)), Ui.Sub, TextFormatFlags.Right | TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping);
            }
            else
            {
                var r = _rows[index];
                if (zebra) using (var zb = new SolidBrush(Ui.Card))
                    g.FillRectangle(zb, 0, y, Width, lh);
                zebra = !zebra;
                var tf = TextFormatFlags.NoPrefix | TextFormatFlags.NoClipping | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
                TextRenderer.DrawText(g, Lang.L(r.Name), Ui.Font(8.75f), new Rectangle(S(12), y, colVal - S(100), lh), Ui.Text,
                    tf | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, Lang.L(Fmt(r.Type, r.Value)), Ui.Font(8.75f), new Rectangle(colVal - S(90), y, S(90), lh),
                    ValueColor(r), tf | TextFormatFlags.Right);
                TextRenderer.DrawText(g, Lang.L(Fmt(r.Type, r.Min)), Ui.Font(8.5f), new Rectangle(colMin - S(80), y, S(80), lh),
                    Ui.Sub, tf | TextFormatFlags.Right);
                TextRenderer.DrawText(g, Lang.L(Fmt(r.Type, r.Max)), Ui.Font(8.5f), new Rectangle(colMax - S(80), y, S(80), lh),
                    Ui.Sub, tf | TextFormatFlags.Right);
            }
            y += lh;
        }
    }

    private Color ValueColor(SensorRow r)
    {
        if (r.Type != SensorType.Temperature || r.Value is not float v) return Ui.Text;
        return v >= 85 ? Ui.Hot : v >= 72 ? Ui.Warm : Ui.Text;
    }

    private static string Fmt(SensorType t, float? value)
    {
        if (value is not float v) return "–";
        return t switch
        {
            SensorType.Temperature => v.ToString("0.0", Inv) + " °C",
            SensorType.Load or SensorType.Control or SensorType.Level or SensorType.Humidity => "%" + v.ToString("0.0", Inv),
            SensorType.Clock => v.ToString("0", Inv) + " MHz",
            SensorType.Frequency => v.ToString("0", Inv) + " Hz",
            SensorType.Power => v.ToString(v < 10 ? "0.00" : "0.0", Inv) + " W",
            SensorType.Voltage => v.ToString("0.000", Inv) + " V",
            SensorType.Current => v.ToString("0.00", Inv) + " A",
            SensorType.Fan => v.ToString("0", Inv) + " RPM",
            SensorType.Data => v.ToString("0.0", Inv) + " GB",
            SensorType.SmallData => v.ToString("0", Inv) + " MB",
            SensorType.Throughput => Rate(v),
            SensorType.Energy => v.ToString("0", Inv) + " mWh",
            SensorType.Noise => v.ToString("0", Inv) + " dBA",
            SensorType.Flow => v.ToString("0.0", Inv) + " L/h",
            SensorType.TimeSpan => TimeSpan.FromSeconds(v).ToString(@"hh\:mm\:ss", Inv),
            _ => v.ToString("0.##", Inv),
        };
    }

    private static string Rate(float b)
    {
        float kb = b / 1024f;
        if (kb < 1000) return kb.ToString(kb < 10 ? "0.0" : "0", Inv) + " KB/s";
        float mb = kb / 1024f;
        return mb.ToString(mb < 100 ? "0.0" : "0", Inv) + " MB/s";
    }
}
