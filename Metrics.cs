namespace ShowMyTemps;

internal enum MetricKind { Temp, Pct, Ghz, Mhz, Watt, Gb, Vram, Rpm, Rate, Time, Fps, Ms }

/// Overlay'de gösterilebilecek tek bir değer.
/// Label: satır başındaki etiket, Prefix: değerin önüne eklenen kısa işaret (R, W, ↓, ↑),
/// Tile: kutular dizilimindeki başlık.
internal sealed record Metric(string Id, string Name, string Label, string Prefix, string Tile, string Group, MetricKind Kind);

internal static class Metrics
{
    public static readonly Metric[] All =
    [
        new("fps", "FPS (ön plandaki oyun)", "FPS", "", "FPS", "fps", MetricKind.Fps),
        new("frametime", "Kare süresi", "FPS", "", "Kare süresi", "fps", MetricKind.Ms),
        new("fps.low", "1% düşük FPS", "FPS", "", "1% düşük", "fps", MetricKind.Fps),
        new("cpu.temp", "İşlemci sıcaklığı", "CPU", "", "CPU", "cpu", MetricKind.Temp),
        new("cpu.load", "İşlemci kullanımı", "CPU", "", "CPU yük", "cpu", MetricKind.Pct),
        new("cpu.clock", "İşlemci saat hızı", "CPU", "", "CPU saat", "cpu", MetricKind.Ghz),
        new("cpu.power", "İşlemci gücü", "CPU", "", "CPU güç", "cpu", MetricKind.Watt),
        new("gpu.temp", "Ekran kartı sıcaklığı", "GPU", "", "GPU", "gpu", MetricKind.Temp),
        new("gpu.hotspot", "Ekran kartı sıcak noktası", "GPU", "", "GPU sıcak nokta", "gpu", MetricKind.Temp),
        new("gpu.load", "Ekran kartı kullanımı", "GPU", "", "GPU yük", "gpu", MetricKind.Pct),
        new("gpu.clock", "Ekran kartı saat hızı", "GPU", "", "GPU saat", "gpu", MetricKind.Mhz),
        new("gpu.power", "Ekran kartı gücü", "GPU", "", "GPU güç", "gpu", MetricKind.Watt),
        new("gpu.vram", "VRAM", "VRAM", "", "VRAM", "gpu", MetricKind.Vram),
        new("gpu.fan", "Ekran kartı fanı", "FAN", "", "GPU fan", "gpu", MetricKind.Rpm),
        new("ram.load", "Bellek kullanımı", "RAM", "", "RAM", "ram", MetricKind.Pct),
        new("ram.used", "Kullanılan bellek", "RAM", "", "RAM", "ram", MetricKind.Gb),
        new("disk.temp", "Disk sıcaklığı", "DISK", "", "Disk", "disk", MetricKind.Temp),
        new("disk.read", "Disk okuma", "DISK", "R ", "Disk R", "disk", MetricKind.Rate),
        new("disk.write", "Disk yazma", "DISK", "W ", "Disk W", "disk", MetricKind.Rate),
        new("net.down", "İndirme", "NET", "↓ ", "İndirme", "net", MetricKind.Rate),
        new("net.up", "Yükleme", "NET", "↑ ", "Yükleme", "net", MetricKind.Rate),
        new("sys.time", "Saat", "SAAT", "", "Saat", "sys", MetricKind.Time),
    ];

    private static readonly Dictionary<string, Metric> ById = All.ToDictionary(m => m.Id);

    public static Metric? Get(string id) => ById.GetValueOrDefault(id);

    /// Hazır düzenlerin de kullandığı değerler (diğerleri sadece Özel düzende çıkar).
    public static bool InPresets(string id) => id is not ("sys.time" or "ram.used" or "frametime" or "fps.low" or "gpu.hotspot");

    public static bool UsesFps(string id) => id is "fps" or "frametime" or "fps.low";

    public static string GroupLabel(string group) => group switch
    {
        "cpu" => "CPU",
        "gpu" => "GPU",
        "ram" => "RAM",
        "disk" => "DISK",
        "fps" => "FPS",
        "net" => "NET",
        _ => "SAAT",
    };

    public static float? Value(string id, Snapshot s) => id switch
    {
        "cpu.temp" => s.CpuTemp,
        "cpu.load" => s.CpuLoad,
        "cpu.clock" => s.CpuClock,
        "cpu.power" => s.CpuPower,
        "gpu.temp" => s.GpuTemp,
        "gpu.load" => s.GpuLoad,
        "gpu.clock" => s.GpuClock,
        "gpu.power" => s.GpuPower,
        "gpu.vram" => s.VramUsed,
        "gpu.fan" => s.GpuFan,
        "ram.load" => s.RamLoad,
        "ram.used" => s.RamUsed,
        "disk.temp" => s.Disks.Length == 0 ? null : s.Disks.Max(d => d.Temp),
        "disk.read" => Sum(s.Disks.Select(d => d.Read)),
        "disk.write" => Sum(s.Disks.Select(d => d.Write)),
        "net.down" => s.NetDown,
        "net.up" => s.NetUp,
        "sys.time" => (float)DateTime.Now.TimeOfDay.TotalMinutes,
        "fps" => s.Fps,
        "frametime" => s.FrameMs,
        "fps.low" => s.FpsLow,
        "gpu.hotspot" => s.GpuHotspot,
        _ => null,
    };

    private static float? Sum(IEnumerable<float?> values)
    {
        float total = 0;
        bool any = false;
        foreach (var v in values)
            if (v is float x) { total += x; any = true; }
        return any ? total : null;
    }

    /// Çubuk ve halka için 0..1 doluluk. Üst sınırı belli olmayanlar (saat, güç, fan, hız)
    /// son okumalardaki en yüksek değere göre ölçeklenir.
    public static float? Fraction(Metric m, Snapshot s, float? value, History? h)
    {
        if (value is not float v) return null;
        float? f = m.Kind switch
        {
            MetricKind.Temp or MetricKind.Pct => v / 100f,
            MetricKind.Vram => s.VramTotal is float t && t > 0 ? v / t : null,
            MetricKind.Gb => s.RamTotal is float t && t > 0 ? v / t : null,
            MetricKind.Time => null,
            MetricKind.Ms => v / 50f,
            _ => v / Math.Max(Math.Max(Floor(m.Kind), v), h?.Max(m.Id) ?? 0),
        };
        return f is float x ? Math.Clamp(x, 0, 1) : null;
    }

    /// Otomatik ölçekte alt sınır: çok küçük değerlerde çubuk boşuna dolu görünmesin.
    public static float Floor(MetricKind k) => k switch
    {
        MetricKind.Ghz or MetricKind.Mhz => 1000,
        MetricKind.Watt => 50,
        MetricKind.Rpm => 1000,
        MetricKind.Rate => 1024 * 1024,
        MetricKind.Fps => 60,
        _ => 1,
    };
}
