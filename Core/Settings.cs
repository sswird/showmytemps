using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ShowMyTemps;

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
    public bool LightOverlay { get; set; }
    public string Accent { get; set; } = "";   // "" = the design's own, "windows" = system accent, or a hex color
    public bool Smooth { get; set; } = true;
    public bool HeatColors { get; set; }
    public int Opacity { get; set; } = 85;
    public int Scale { get; set; } = 100;
    public int Radius { get; set; } = 8;

    // overlay position: distance in pixels from the chosen edges of a monitor, so it stays put when its size changes
    public string Monitor { get; set; } = "";
    public bool AnchorRight { get; set; }
    public bool AnchorBottom { get; set; }
    public int OffsetX { get; set; } = 12;
    public int OffsetY { get; set; } = 12;

    public HashSet<string> Items { get; set; } = ["fps", "cpu.temp", "cpu.load", "gpu.temp", "gpu.load", "ram.load", "disk.temp"];

    public bool Alerts { get; set; } = true;
    public Dictionary<string, int[]> Limits { get; set; } = new() { ["cpu"] = [80, 90], ["gpu"] = [78, 87], ["disk"] = [60, 70] };

    // low 16 bits: virtual key; 0x10000 shift, 0x20000 ctrl, 0x40000 alt
    public int[] Hotkeys { get; set; } = [.. DefaultHotkeys];
    public static readonly int[] DefaultHotkeys = [0x30078, 0x30079, 0x30077];

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ShowMyTemps");
    static string FilePath => Path.Combine(Dir, "settings-v2.json");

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
            if (File.Exists(FilePath)) return (JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new()).Fix();
        }
        catch
        {
            // unreadable file: keep it for inspection, start clean
            try { File.Move(FilePath, FilePath + ".bad", true); } catch { }
            return new();
        }
        try { return ImportV1(File.ReadAllText(Path.Combine(Dir, "settings.json"))); }
        catch { return new(); } // no v1, or unreadable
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
        s.HeatColors = Get("Accent", "") == "heat";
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
        Opacity = Math.Clamp(Opacity, 0, 100);
        Scale = Math.Clamp(Scale, 60, 250);
        Radius = Math.Clamp(Radius, 0, 20);
        Accent ??= "";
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
