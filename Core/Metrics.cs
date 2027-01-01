using System.Globalization;

namespace ShowMyTemps;

enum Kind { Temp, Percent, Clock, Watt, GB, Rpm, Rate, Fps, Ms, Time }

/// One value the overlay can show. Wide: the widest realistic value, used to reserve space so the overlay never jitters.
record Metric(string Id, string Group, Kind Kind, string En, string Tr, float Wide)
{
    public string Name => Lang.L(En, Tr);
}

/// One round of readings. A metric that could not be read is simply missing from Values.
class Reading
{
    public Dictionary<string, float> Values = [];
    public string CpuName = "", GpuName = "";
    public float VramTotal, RamTotal;
    public string? Error;
    public List<SensorRow> All = [];

    public float? this[string id] => Values.TryGetValue(id, out var v) ? v : null;
}

record struct SensorRow(string Hardware, string Name, string Type, float? Value, float? Min, float? Max);

static class Lang
{
    public static bool Turkish;
    public static string L(string en, string tr) => Turkish ? tr : en;
}

static class Metrics
{
    const float MB = 1024 * 1024;

    // ids match v1 so its settings can be imported
    public static readonly Metric[] All =
    [
        new("fps", "fps", Kind.Fps, "FPS", "FPS", 999),
        new("fps.low", "fps", Kind.Fps, "1% low FPS", "%1 düşük FPS", 999),
        new("frametime", "fps", Kind.Ms, "Frame time", "Kare süresi", 99.9f),
        new("cpu.temp", "cpu", Kind.Temp, "Temperature", "Sıcaklık", 100),
        new("cpu.load", "cpu", Kind.Percent, "Usage", "Kullanım", 100),
        new("cpu.clock", "cpu", Kind.Clock, "Clock speed", "Saat hızı", 8880),
        new("cpu.power", "cpu", Kind.Watt, "Power", "Güç", 888),
        new("gpu.temp", "gpu", Kind.Temp, "Temperature", "Sıcaklık", 100),
        new("gpu.load", "gpu", Kind.Percent, "Usage", "Kullanım", 100),
        new("gpu.hotspot", "gpu", Kind.Temp, "Hot spot", "Sıcak nokta", 100),
        new("gpu.clock", "gpu", Kind.Clock, "Clock speed", "Saat hızı", 8880),
        new("gpu.power", "gpu", Kind.Watt, "Power", "Güç", 888),
        new("gpu.vram", "gpu", Kind.GB, "Video memory", "Ekran belleği", 88.8f),
        new("gpu.fan", "gpu", Kind.Rpm, "Fan", "Fan", 8888),
        new("ram.load", "ram", Kind.Percent, "Usage", "Kullanım", 100),
        new("ram.used", "ram", Kind.GB, "Used", "Kullanılan", 88.8f),
        new("disk.temp", "disk", Kind.Temp, "Hottest disk", "En sıcak disk", 100),
        new("disk.read", "disk", Kind.Rate, "Read", "Okuma", 888 * MB),
        new("disk.write", "disk", Kind.Rate, "Write", "Yazma", 888 * MB),
        new("net.down", "net", Kind.Rate, "Download", "İndirme", 888 * MB),
        new("net.up", "net", Kind.Rate, "Upload", "Yükleme", 888 * MB),
        new("sys.time", "sys", Kind.Time, "Clock", "Saat", 1439),
    ];

    public static readonly string[] Groups = ["fps", "cpu", "gpu", "ram", "disk", "net", "sys"];

    public static string GroupName(string g) => g switch
    {
        "cpu" => Lang.L("Processor", "İşlemci"),
        "gpu" => Lang.L("Graphics card", "Ekran kartı"),
        "ram" => Lang.L("Memory", "Bellek"),
        "disk" => Lang.L("Disks", "Diskler"),
        "net" => Lang.L("Network", "Ağ"),
        "sys" => Lang.L("Other", "Diğer"),
        _ => Lang.L("Game", "Oyun"),
    };

    public static string Short(string g) => g == "sys" ? Lang.L("TIME", "SAAT") : g.ToUpperInvariant();

    /// Value split into number and unit, so designs can draw the unit smaller.
    public static (string Num, string Unit) Format(Metric m, float? value, bool fahrenheit)
    {
        if (value is not float v) return ("–", "");
        string F(float x, string f) => x.ToString(f, CultureInfo.InvariantCulture);
        switch (m.Kind)
        {
            case Kind.Temp: return (F(fahrenheit ? v * 9 / 5 + 32 : v, "0"), fahrenheit ? "°F" : "°C");
            case Kind.Percent: return (F(v, "0"), "%");
            case Kind.Clock: return (F(v / 1000, "0.00"), " GHz");
            case Kind.Watt: return (F(v, "0"), " W");
            case Kind.GB: return (F(v, "0.0"), " GB");
            case Kind.Rpm: return (F(v, "0"), " RPM");
            case Kind.Ms: return (F(v, "0.0"), " ms");
            case Kind.Time: return ($"{(int)v / 60:00}:{(int)v % 60:00}", "");
            case Kind.Rate:
                // 999.5 KB/s rounds up to "1000", so switch to MB a little early
                return v < 999 * 1024 ? (F(v / 1024, "0"), " KB/s") : (F(v / MB, v < 99.95f * MB ? "0.0" : "0"), " MB/s");
            default: return (F(v, "0"), "");
        }
    }

    /// 0..1 fill for bars and rings; null when the metric has no meaningful maximum.
    public static double? Fraction(Metric m, Reading r)
    {
        if (r[m.Id] is not float v) return null;
        double? f = m.Kind switch
        {
            Kind.Temp or Kind.Percent => v / 100,
            Kind.GB => (m.Group == "gpu" ? r.VramTotal : r.RamTotal) is > 0 and var t ? v / t : null,
            _ => null,
        };
        return f is double d ? Math.Clamp(d, 0, 1) : null;
    }
}

/// The last readings of every metric, oldest first.
class History
{
    public const int Length = 120;
    readonly Dictionary<string, List<float>> _series = [];

    public void Add(Reading r)
    {
        foreach (var (id, v) in r.Values)
        {
            if (!_series.TryGetValue(id, out var s)) _series[id] = s = [];
            s.Add(v);
            if (s.Count > Length) s.RemoveAt(0);
        }
    }

    public IReadOnlyList<float> this[string id] => _series.TryGetValue(id, out var s) ? s : [];
}
