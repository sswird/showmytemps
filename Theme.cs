namespace ShowMyTemps;

internal sealed record Theme(
    string Id,
    string Name,
    Color Bg,
    Color Fg,
    Color Dim,
    Color Faint,
    Color Warm,
    Color Hot,
    Color Bar,
    Color Track,
    Color Border,
    string Font,
    int SuggestedBackground,
    bool SuggestedShadow)
{
    private static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);
    private static Color A(int a, int r, int g, int b) => Color.FromArgb(a, r, g, b);

    public static readonly Theme[] All =
    [
        new("grafit", "Koyu",
            C(22, 21, 20), C(240, 237, 232), C(146, 142, 136), C(104, 101, 96),
            C(240, 186, 84), C(246, 102, 88),
            A(240, 155, 108, 255), A(30, 255, 255, 255), A(24, 255, 255, 255),
            "Google Sans", 84, false),

        new("kagit", "Açık",
            C(244, 241, 234), C(34, 33, 31), C(118, 114, 106), C(158, 153, 144),
            C(190, 122, 14), C(198, 56, 44),
            A(230, 40, 38, 35), A(30, 0, 0, 0), A(34, 0, 0, 0),
            "Google Sans", 94, false),

        new("gece", "Lacivert",
            C(13, 19, 32), C(220, 228, 240), C(120, 136, 162), C(86, 100, 126),
            C(240, 190, 90), C(255, 112, 112),
            A(235, 127, 167, 217), A(32, 160, 190, 230), A(30, 140, 170, 220),
            "Google Sans", 86, false),

        new("fosfor", "Yeşil terminal",
            C(6, 10, 6), C(150, 235, 140), C(78, 134, 72), C(54, 96, 52),
            C(230, 222, 92), C(255, 112, 82),
            A(235, 110, 214, 100), A(34, 110, 214, 100), A(40, 110, 214, 100),
            "Google Sans", 90, false),

        new("kehribar", "Turuncu terminal",
            C(14, 10, 5), C(245, 182, 80), C(156, 108, 42), C(112, 78, 30),
            C(255, 222, 130), C(255, 96, 60),
            A(235, 245, 170, 60), A(34, 245, 170, 60), A(40, 245, 170, 60),
            "Google Sans", 90, false),

        new("cam", "Saydam",
            C(0, 0, 0), C(255, 255, 255), C(214, 218, 224), C(176, 180, 188),
            C(255, 204, 96), C(255, 116, 104),
            A(235, 255, 255, 255), A(70, 255, 255, 255), A(0, 0, 0, 0),
            "Google Sans", 16, true),

        new("adacayi", "Haki",
            C(22, 26, 23), C(227, 230, 223), C(134, 147, 136), C(100, 112, 102),
            C(226, 184, 96), C(232, 112, 96),
            A(235, 156, 186, 152), A(32, 156, 184, 154), A(26, 156, 184, 154),
            "Google Sans", 86, false),

        new("pist", "Siyah kırmızı",
            C(18, 18, 18), C(246, 246, 246), C(142, 142, 142), C(102, 102, 102),
            C(255, 196, 60), C(255, 72, 48),
            A(240, 255, 92, 46), A(34, 255, 255, 255), A(22, 255, 255, 255),
            "Google Sans", 88, false),

        new("kar", "Açık mavi",
            C(236, 241, 246), C(24, 32, 44), C(102, 114, 130), C(148, 158, 172),
            C(196, 126, 18), C(204, 58, 48),
            A(230, 40, 92, 152), A(30, 20, 40, 60), A(36, 20, 40, 60),
            "Google Sans", 93, false),

        new("kahve", "Kahve",
            C(28, 22, 18), C(238, 226, 212), C(160, 138, 118), C(120, 102, 86),
            C(236, 182, 92), C(240, 102, 82),
            A(235, 204, 164, 122), A(32, 204, 164, 122), A(26, 204, 164, 122),
            "Google Sans", 88, false),

        new("okyanus", "Turkuaz",
            C(8, 24, 30), C(214, 240, 240), C(110, 160, 166), C(76, 120, 126),
            C(240, 200, 100), C(255, 112, 100),
            A(235, 82, 202, 200), A(32, 82, 202, 200), A(30, 82, 202, 200),
            "Google Sans", 86, false),

        new("lav", "Turuncu",
            C(16, 10, 10), C(255, 232, 222), C(170, 122, 112), C(122, 86, 80),
            C(255, 192, 72), C(255, 82, 52),
            A(240, 255, 98, 58), A(34, 255, 98, 58), A(30, 255, 98, 58),
            "Google Sans", 88, false),

        new("murdum", "Mor",
            C(27, 18, 25), C(240, 228, 236), C(156, 128, 148), C(116, 94, 110),
            C(240, 188, 112), C(250, 110, 120),
            A(235, 218, 156, 186), A(30, 218, 156, 186), A(26, 218, 156, 186),
            "Google Sans", 86, false),

        new("neon", "Neon mor",
            C(13, 10, 22), C(240, 234, 255), C(150, 138, 184), C(104, 96, 132),
            C(244, 196, 96), C(255, 96, 120),
            A(245, 168, 120, 255), A(34, 190, 160, 255), A(46, 170, 130, 255),
            "Google Sans", 86, false),

        new("kontrast", "Yüksek kontrast",
            C(0, 0, 0), C(255, 255, 255), C(205, 205, 205), C(160, 160, 160),
            C(255, 216, 0), C(255, 64, 64),
            A(255, 255, 255, 255), A(70, 255, 255, 255), A(110, 255, 255, 255),
            "Google Sans", 100, false),
    ];

    public static Theme Get(string? id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];

    /// "Çubuk rengi" seçicisindeki hazır renkler.
    public static readonly (string Name, Color Color)[] Accents =
    [
        ("Krem", C(232, 228, 220)),
        ("Buz", C(143, 184, 222)),
        ("Nane", C(140, 199, 161)),
        ("Turkuaz", C(111, 201, 195)),
        ("Amber", C(226, 178, 90)),
        ("Mercan", C(229, 123, 106)),
        ("Gül", C(217, 154, 184)),
        ("Lavanta", C(170, 156, 224)),
    ];

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color? FromHex(string? hex)
    {
        if (string.IsNullOrEmpty(hex) || hex.Length != 7 || hex[0] != '#') return null;
        try { return Color.FromArgb(Convert.ToInt32(hex[1..], 16) | unchecked((int)0xFF000000)); }
        catch { return null; }
    }
}

/// Overlay düzen stilleri: aynı veriler, farklı yerleşim.
internal static class Layouts
{
    public const int Panel = 0, Strip = 1, Compact = 2, TempsOnly = 3, Mini = 4, Gauges = 5, Graph = 6, Custom = 7,
        Cards = 8, VBars = 9, Fill = 10, Badges = 11, Dock = 12, Digital = 13, Poster = 14, Terminal = 15, Dots = 16,
        Duo = 17, Waves = 18;

    public static readonly (string Name, string Desc)[] All =
    [
        ("Detaylı", ""),
        ("Yatay", ""),
        ("Kompakt", ""),
        ("Sadece sıcaklık", ""),
        ("Tek satır", ""),
        ("Gösterge", ""),
        ("Grafik", ""),
        ("Özel", ""),
        ("Kartlar", ""),
        ("Dikey çubuklar", ""),
        ("İlerleme çubukları", ""),
        ("Rozetler", ""),
        ("Dikey şerit", ""),
        ("Dijital", ""),
        ("Büyük rakamlar", ""),
        ("Terminal", ""),
        ("Noktalar", ""),
        ("İkili", ""),
        ("Dalgalar", ""),
    ];

    /// Menülerdeki sıra: benzerler yan yana, Özel en sonda (numaralar kayıtlı ayarlarla uyumlu kalsın diye değişmez).
    public static readonly int[] MenuOrder =
        [Panel, Cards, Compact, Duo, Fill, VBars, Gauges, Graph, Waves, Badges, Dock, Digital, Poster, Terminal,
         TempsOnly, Strip, Mini, Dots, Custom];

    /// Özel düzenin dizilimleri.
    public static readonly string[] Arrangements = ["Satırlar", "Gruplu", "Yatay", "Kutular"];

    /// Özel düzende her değer için gösterim biçimi.
    public static readonly string[] Styles = ["Sayı", "Çubuk", "Grafik", "Halka"];
}

/// Son okumaların halka tamponu, her değer için ayrı seri (NaN = veri yok).
internal sealed class History
{
    public const int Len = 90;
    private readonly Dictionary<string, float[]> _series = [];
    private static readonly float[] Empty = new float[Len];
    public int Count { get; private set; }
    private int _head;

    public History()
    {
        foreach (var m in Metrics.All) _series[m.Id] = new float[Len];
    }

    public float[] Series(string id) => _series.GetValueOrDefault(id) ?? Empty;

    public float[] CpuTemp => _series["cpu.temp"];
    public float[] CpuLoad => _series["cpu.load"];
    public float[] GpuTemp => _series["gpu.temp"];
    public float[] GpuLoad => _series["gpu.load"];
    public float[] RamLoad => _series["ram.load"];
    public float[] NetDown => _series["net.down"];
    public float[] NetUp => _series["net.up"];

    public void Push(Snapshot s)
    {
        if (!s.Ready) return;
        foreach (var m in Metrics.All)
            _series[m.Id][_head] = Metrics.Value(m.Id, s) ?? float.NaN;
        _head = (_head + 1) % Len;
        if (Count < Len) Count++;
    }

    /// i = 0 en eski, Count-1 en yeni.
    public float At(float[] series, int i) => series[(_head - Count + i + Len * 2) % Len];

    public float Max(string id)
    {
        var s = Series(id);
        float max = 0;
        for (int i = 0; i < Count; i++)
        {
            float v = At(s, i);
            if (!float.IsNaN(v) && v > max) max = v;
        }
        return max;
    }
}

/// Uygulama açıldığından (ya da sıfırlandığından) beri görülen en düşük / en yüksek değerler.
internal sealed class SessionStats
{
    public float? CpuMin, CpuMax, GpuMin, GpuMax, DiskMax, CpuPowerMax, GpuPowerMax;
    public DateTime Since { get; private set; } = DateTime.Now;

    public void Push(Snapshot s)
    {
        if (!s.Ready) return;
        Track(ref CpuMin, ref CpuMax, s.CpuTemp);
        Track(ref GpuMin, ref GpuMax, s.GpuTemp);
        foreach (var d in s.Disks) Max(ref DiskMax, d.Temp);
        Max(ref CpuPowerMax, s.CpuPower);
        Max(ref GpuPowerMax, s.GpuPower);
    }

    public void Reset()
    {
        CpuMin = CpuMax = GpuMin = GpuMax = DiskMax = CpuPowerMax = GpuPowerMax = null;
        Since = DateTime.Now;
    }

    private static void Track(ref float? min, ref float? max, float? v)
    {
        if (v is not float x) return;
        if (min is not float a || x < a) min = x;
        if (max is not float b || x > b) max = x;
    }

    private static void Max(ref float? max, float? v)
    {
        if (v is float x && (max is not float b || x > b)) max = x;
    }
}
