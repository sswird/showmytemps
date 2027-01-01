using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ShowMyTemps;

/// What the user changed about one design. Empty or null means: as the design was drawn.
class Look
{
    public string Back { get; set; } = "";
    public string Text { get; set; } = "";
    public string Accent { get; set; } = "";   // also "windows"
    public string Font { get; set; } = "";
    public Dictionary<string, string> Parts { get; set; } = []; // color per group: cpu, gpu...
    public int? Opacity { get; set; }
    public int? Radius { get; set; }
    public bool? Outline { get; set; }
    public bool HeatColors { get; set; }
}

class Settings
{
    public string Language { get; set; } = "en";
    public string AppTheme { get; set; } = "System";
    public bool Fahrenheit { get; set; }
    public int IntervalMs { get; set; } = 1000;
    public bool StartHidden { get; set; }
    public bool TrayHintShown { get; set; }
    public bool Welcomed { get; set; }
    public bool Splash { get; set; } = true;

    public bool Shown { get; set; } = true;
    public bool FullscreenOnly { get; set; }
    public int Design { get; set; }
    public Dictionary<int, Look> Looks { get; set; } = [];
    public bool Smooth { get; set; } = true;
    public int Scale { get; set; } = 100;

    // overlay position: distance in pixels from the chosen edges of a monitor, so it stays put when its size changes
    public string Monitor { get; set; } = "";
    public bool AnchorRight { get; set; }
    public bool AnchorBottom { get; set; }
    public int OffsetX { get; set; } = 12;
    public int OffsetY { get; set; } = 12;

    public HashSet<string> Items { get; set; } = ["fps", "cpu.temp", "cpu.load", "gpu.temp", "gpu.load", "ram.load", "disk.temp"];
    public List<string> Order { get; set; } = [];                // metric ids; decides the order of groups and of the values in them
    public Dictionary<string, string> Names { get; set; } = [];  // the user's own label per group
    public bool DeviceNames { get; set; }                        // "RTX 5070" instead of "GPU"

    public bool WindowsAccent { get; set; }
    public bool Alerts { get; set; } = true;
    public Dictionary<string, int[]> Limits { get; set; } = new() { ["cpu"] = [80, 90], ["gpu"] = [78, 87], ["disk"] = [60, 70] };

    // low 16 bits: virtual key; 0x10000 shift, 0x20000 ctrl, 0x40000 alt
    public int[] Hotkeys { get; set; } = [.. DefaultHotkeys];
    public static readonly int[] DefaultHotkeys = [0x30078, 0x30079, 0x30077];

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ShowMyTemps");
    static string FilePath => Path.Combine(Dir, "settings-v2.json");

    public Look LookOf(int design) => Looks.TryGetValue(design, out var l) ? l : new();
    /// The current design's look, created on the first change.
    [JsonIgnore] public Look Look => Looks.TryGetValue(Design, out var l) ? l : Looks[Design] = new();

    /// Groups in display order, each with all of its metrics in display order.
    public IEnumerable<IGrouping<string, Metric>> Ordered() => Order.Select(id => Metrics.All.First(m => m.Id == id)).GroupBy(m => m.Group);

    /// 0 normal, 1 warm, 2 hot.
    public int Heat(Metric m, float? v)
    {
        if (m.Kind != Kind.Temp || v is not float t || !Limits.TryGetValue(m.Group, out var l)) return 0;
        int extra = m.Id == "gpu.hotspot" ? 12 : 0; // the hot spot normally runs about this much above the core
        return t >= l[1] + extra ? 2 : t >= l[0] + extra ? 1 : 0;
    }

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath)) return Parse(File.ReadAllText(FilePath));
        }
        catch
        {
            // unreadable file: keep it for inspection, start clean
            try { File.Move(FilePath, FilePath + ".bad", true); } catch { }
            return new Settings().Fix();
        }
        try { return ImportV1(File.ReadAllText(Path.Combine(Dir, "settings.json"))); }
        catch { return new Settings().Fix(); } // no v1, or unreadable
    }

    public static Settings Parse(string json)
    {
        var s = JsonSerializer.Deserialize<Settings>(json) ?? new();
        // up to 2.1 there was one look for all designs: give it to the design that was in use
        if (JsonNode.Parse(json) is JsonObject o && o["Opacity"] is JsonValue opacity && s.Looks is not { Count: > 0 })
        {
            bool light = (bool?)o["LightOverlay"] == true;
            s.Looks = new()
            {
                [s.Design] = new()
                {
                    Opacity = (int)opacity, Radius = (int?)o["Radius"], HeatColors = (bool?)o["HeatColors"] == true, Accent = (string?)o["Accent"] ?? "",
                    Back = light ? "#F6F6F6" : "", Text = light ? "#1B1B1B" : "",
                },
            };
        }
        return s.Fix();
    }

    public static Settings ImportV1(string json)
    {
        var o = JsonNode.Parse(json)!.AsObject();
        T Get<T>(string key, T fallback) => o[key] is JsonValue v && v.TryGetValue<T>(out var x) ? x : fallback;
        var s = new Settings();
        s.Language = Get("Language", s.Language);
        s.Fahrenheit = Get("Fahrenheit", false);
        s.IntervalMs = Get("IntervalMs", s.IntervalMs);
        s.StartHidden = Get("StartMinimized", false);
        s.TrayHintShown = Get("TrayHintShown", false);
        s.FullscreenOnly = Get("Visibility", 0) == 1;
        s.Scale = Get("Scale", s.Scale);
        s.Alerts = Get("Alerts", true);
        if (Get("Accent", "") == "heat") s.Look.HeatColors = true;
        s.Limits = new()
        {
            ["cpu"] = [Get("CpuWarn", 80), Get("CpuHot", 90)],
            ["gpu"] = [Get("GpuWarn", 78), Get("GpuHot", 87)],
            ["disk"] = [Get("DiskWarn", 60), Get("DiskHot", 70)],
        };
        s.Hotkeys = [Get("HkToggle", DefaultHotkeys[0]), Get("HkLock", DefaultHotkeys[1]), Get("HkLayout", DefaultHotkeys[2])];
        if (o["Items"] is JsonArray items)
            s.Items = [.. items.Where(i => (bool?)i?["On"] == true).Select(i => (string?)i!["Id"] ?? "")];
        return s.Fix();
    }

    /// The file can be edited by hand or come from another version: force everything into range.
    Settings Fix()
    {
        var d = new Settings();
        if (Language != "tr") Language = "en";
        if (AppTheme is not ("Light" or "Dark")) AppTheme = "System";
        IntervalMs = Math.Clamp(IntervalMs, 250, 5000);
        Design = Math.Clamp(Design, 0, OverlayView.Designs.Length - 1);
        Scale = Math.Clamp(Scale, 60, 250);
        Looks ??= [];
        foreach (var l in Looks.Values.Where(l => l != null))
        {
            (l.Back, l.Text, l.Accent, l.Font, l.Parts) = (l.Back ?? "", l.Text ?? "", l.Accent ?? "", l.Font ?? "", l.Parts ?? []);
            (l.Opacity, l.Radius) = (l.Opacity is int a ? Math.Clamp(a, 0, 100) : null, l.Radius is int b ? Math.Clamp(b, 0, 40) : null);
        }
        foreach (var k in Looks.Where(p => p.Value == null).Select(p => p.Key).ToList()) Looks.Remove(k);
        Names ??= [];
        Order = [.. (Order ?? []).Where(id => Metrics.All.Any(m => m.Id == id)).Distinct()];
        // new metrics join the rest of their group
        foreach (var m in Metrics.All.Where(m => !Order.Contains(m.Id)))
        {
            int last = Order.FindLastIndex(id => Metrics.All.First(x => x.Id == id).Group == m.Group);
            Order.Insert(last < 0 ? Order.Count : last + 1, m.Id);
        }
        Monitor ??= "";
        Items = [.. (Items ?? d.Items).Where(id => Metrics.All.Any(m => m.Id == id))];
        Limits ??= d.Limits;
        foreach (var (g, l) in d.Limits)
            if (!Limits.TryGetValue(g, out var mine) || mine is not { Length: 2 } || mine[0] >= mine[1]) Limits[g] = l;
        if (Hotkeys is not { Length: 3 }) Hotkeys = d.Hotkeys;
        return this;
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        // write beside it and swap, so a crash mid-write cannot leave half a file
        File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(FilePath + ".tmp", FilePath, true);
    }
}
