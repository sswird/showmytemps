using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShowMyTemps;

/// Overlay'deki tek bir değerin ayarı: açık mı, nasıl gösterilsin (Layouts.Styles).
internal sealed class OverlayItem
{
    public string Id { get; set; } = "";
    public bool On { get; set; } = true;
    public int Style { get; set; }
}

internal sealed class Settings
{
    // --- konum & davranış ---
    public int X { get; set; } = int.MinValue;
    public int Y { get; set; } = int.MinValue;
    public int Layout { get; set; }               // Layouts.All içindeki sıra
    /// Eski sürümlerden kalma; okunur, Layout'a çevrilir.
    public bool Horizontal { get; set; }
    /// Kilitliyken tıklamalar oyuna geçer. Ayar penceresi açıkken overlay her durumda taşınabilir.
    public bool Locked { get; set; } = true;
    public int LockRev { get; set; }
    public int IntervalMs { get; set; } = 1000;
    public bool Fahrenheit { get; set; }
    public bool StartMinimized { get; set; }
    public bool Alerts { get; set; } = true;
    public bool TrayHintShown { get; set; }

    // --- ayar penceresinin son boyutu ---
    public int WinX { get; set; }
    public int WinY { get; set; }
    public int WinW { get; set; }
    public int WinH { get; set; }
    public bool WinMax { get; set; }
    public int WinRev { get; set; }

    /// Ayar dosyası yoksa true: ilk açılışta pencere her durumda gösterilir.
    [JsonIgnore]
    public bool IsFirstRun { get; private set; }

    // --- görünüm ---
    public string Theme { get; set; } = "grafit";
    public string Font { get; set; } = "";       // boş = temanın yazı tipi
    public int Scale { get; set; } = 100;        // %
    public int Background { get; set; } = 82;    // arka plan opaklığı %
    public int Radius { get; set; } = 4;         // px
    public int Density { get; set; } = 1;        // 0 dar, 1 normal, 2 geniş
    public int BarStyle { get; set; } = 1;       // 0 yok, 1 ince, 2 kalın
    public string Accent { get; set; } = "";     // boş = temanın rengi, "heat" ısıya göre, yoksa #RRGGBB
    public bool Border { get; set; } = true;
    public int LabelStyle { get; set; }          // 0 yazı, 1 ikon
    public bool Splash { get; set; } = true;          // açılış ekranı

    // --- overlay: renk ve yazı ---
    public string LabelColor { get; set; } = "";      // "" tema, "groups" bileşene göre, "#RRGGBB"
    public string ValueColor { get; set; } = "";      // "" tema, "heat" ısıya göre, "#RRGGBB"
    public string BgColor { get; set; } = "";         // "" tema, "#RRGGBB"
    public string BorderColor { get; set; } = "";     // "" tema, "accent", "#RRGGBB"
    public int TextFx { get; set; }                   // 0 yok, 1 gölge, 2 kontur
    public int ValueWeight { get; set; }              // 0 normal, 1 hep kalın, 2 ince
    public int ValueSize { get; set; } = 100;         // %
    public int LabelSize { get; set; } = 100;         // %
    public int TempSymbol { get; set; }               // 0 °C, 1 sadece °
    /// Bölüm etiketlerinin yeniden adlandırılmış hâli ("CPU" -> "İşlemci" gibi).
    public Dictionary<string, string> Labels { get; set; } = [];

    public int BarShape { get; set; }                 // 0 kapsül, 1 düz, 2 bölmeli
    public string OverlayTitle { get; set; } = "";    // panelin üstünde başlık (boşsa yok)
    public bool HoverFade { get; set; } = true;       // fare üstündeyken soluklaş
    public bool GameCalm { get; set; } = true;        // tam ekran oyun öndeyken animasyon yok
    public bool DecimalDot { get; set; }              // 4.85 (kapalıyken 4,85)
    public bool PercentAfter { get; set; }            // 38% (kapalıyken %38)

    // --- overlay: yerleşim ---
    public int Padding { get; set; } = 100;           // iç boşluk %
    public int BorderWidth { get; set; } = 1;         // 1 ince, 2 kalın
    public bool Separators { get; set; }              // bölümler arasında ince çizgi
    public int GraphLen { get; set; } = 90;           // grafiklerde gösterilen ölçüm sayısı
    public int Opacity { get; set; } = 100;           // overlay'in tamamı %
    public int ShadowStrength { get; set; } = 100;    // panel gölgesi %
    public int EdgeMargin { get; set; } = 8;          // ekran kenarına uzaklık (px)

    // --- ana pencere ---
    public int UiScale { get; set; } = 100;           // %
    public int UiCorners { get; set; } = 1;           // 0 keskin, 1 normal, 2 yuvarlak
    public int AnimSpeed { get; set; } = 2;           // 0 kapalı, 1 hızlı, 2 normal, 3 yavaş
    public bool ShowPreview { get; set; } = true;
    public int PreviewBg { get; set; }                // 0 masaüstü, 1 koyu, 2 açık, 3 resim
    public string PreviewImage { get; set; } = "";
    public bool MainTopMost { get; set; }
    public bool ShowReadouts { get; set; } = true;    // üst şeritte canlı değerler
    /// İlk açılış kurulumu tamamlandı mı (tamamlanmadıysa açılışta sorular sorulur).
    public bool SetupDone { get; set; }
    /// Açık bırakılan katlanır bölümler (Overlay sekmesi).
    public List<string> OpenSections { get; set; } = [];
    public int UiRev { get; set; }

    [JsonIgnore] public bool Animations => AnimSpeed > 0;
    public bool OverlayAnim { get; set; } = true;     // overlay'de değerler yeni okumaya kayarak geçsin
    public bool HotPulse { get; set; } = true;        // kırmızı sınırı geçen değer yanıp sönsün
    public int PanelStyle { get; set; }               // 0 düz, 1 cam, 2 çerçeve
    public bool PanelShadow { get; set; } = true;     // panelin altında yumuşak gölge
    public bool AccentStrip { get; set; }             // panelin solunda renk şeridi
    public int Visibility { get; set; }               // 0 her zaman, 1 sadece tam ekran uygulamalarda
    public string Language { get; set; } = "en";        // ilk açılışta her zaman İngilizce
    public string UiTone { get; set; } = "sicak";
    public string UiAccent { get; set; } = "mor";

    // --- gösterilecek değerler ---
    public List<OverlayItem> Items { get; set; } = DefaultItems();
    public int Arrange { get; set; }             // Özel düzen: Layouts.Arrangements
    public int GridCols { get; set; } = 3;       // Özel düzen, kutular: sütun sayısı
    public bool ShowNames { get; set; } = true;

    // Hazır düzenler bu listeden okur: bir bölüm, içinden en az bir değer açıksa görünür.
    [JsonIgnore] public bool ShowCpu => AnyOn("cpu.");
    [JsonIgnore] public bool ShowGpu => AnyOn("gpu.");
    [JsonIgnore] public bool ShowRam => AnyOn("ram.");
    [JsonIgnore] public bool ShowDisk => AnyOn("disk.");
    [JsonIgnore] public bool ShowNet => AnyOn("net.");
    [JsonIgnore] public bool CpuClock => IsOn("cpu.clock");
    [JsonIgnore] public bool CpuPower => IsOn("cpu.power");
    [JsonIgnore] public bool GpuClock => IsOn("gpu.clock");
    [JsonIgnore] public bool GpuPower => IsOn("gpu.power");
    [JsonIgnore] public bool GpuVram => IsOn("gpu.vram");
    [JsonIgnore] public bool GpuFan => IsOn("gpu.fan");
    [JsonIgnore] public bool DiskRates => IsOn("disk.read") || IsOn("disk.write");
    [JsonIgnore] public bool ShowFps => IsOn("fps");
    [JsonIgnore] public bool WantFps => IsOn("fps") || IsOn("frametime") || IsOn("fps.low");

    public bool IsOn(string id)
    {
        foreach (var i in Items) if (i.On && i.Id == id) return true;
        return false;
    }

    private bool AnyOn(string prefix)
    {
        foreach (var i in Items) if (i.On && i.Id.StartsWith(prefix, StringComparison.Ordinal)) return true;
        return false;
    }

    public static List<OverlayItem> DefaultItems() =>
    [
        .. Metrics.All.Select(m => new OverlayItem
        {
            Id = m.Id,
            On = DefaultOn(m.Id),
            Style = m.Id switch { "cpu.load" or "gpu.load" or "ram.load" => 1, "net.down" => 2, _ => 0 },
        }),
    ];

    // ilk açılışta sade bir overlay: sıcaklıklar, yükler, bellek ve FPS (kurulumdaki "Basit" seçimiyle aynı)
    private static bool DefaultOn(string id) =>
        id is "fps" or "cpu.temp" or "cpu.load" or "gpu.temp" or "gpu.load" or "ram.load" or "disk.temp";

    // eski sürümlerin varsayılanı: neredeyse her şey açık (overlay'i kalabalık yapıyordu)
    private static bool OldDefaultOn(string id) => id is not ("ram.used" or "sys.time" or "frametime" or "fps.low" or "gpu.hotspot");

    // --- eski sürümlerin bölüm anahtarları: sadece okunur, Items'a çevrilir, bir daha yazılmaz ---
    [JsonPropertyName("ShowCpu"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldShowCpu { get; set; }
    [JsonPropertyName("ShowGpu"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldShowGpu { get; set; }
    [JsonPropertyName("ShowRam"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldShowRam { get; set; }
    [JsonPropertyName("ShowDisk"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldShowDisk { get; set; }
    [JsonPropertyName("ShowNet"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldShowNet { get; set; }
    [JsonPropertyName("CpuClock"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldCpuClock { get; set; }
    [JsonPropertyName("CpuPower"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldCpuPower { get; set; }
    [JsonPropertyName("GpuClock"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldGpuClock { get; set; }
    [JsonPropertyName("GpuPower"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldGpuPower { get; set; }
    [JsonPropertyName("GpuVram"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldGpuVram { get; set; }
    [JsonPropertyName("GpuFan"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldGpuFan { get; set; }
    [JsonPropertyName("DiskRates"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldDiskRates { get; set; }

    [JsonPropertyName("Shadow"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldShadow { get; set; }
    [JsonPropertyName("Animations"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? OldAnimations { get; set; }

    // --- uyarı eşikleri (°C) ---
    public int CpuWarn { get; set; } = 80;
    public int CpuHot { get; set; } = 90;
    public int GpuWarn { get; set; } = 78;
    public int GpuHot { get; set; } = 87;
    public int DiskWarn { get; set; } = 60;
    public int DiskHot { get; set; } = 70;

    // --- kısayollar (Keys değeri, 0 = yok) ---
    public int HkToggle { get; set; } = DefaultHkToggle;
    public int HkLock { get; set; } = DefaultHkLock;
    public int HkLayout { get; set; } = DefaultHkLayout;

    public const int DefaultHkToggle = (int)(Keys.Control | Keys.Shift | Keys.F9);
    public const int DefaultHkLock = (int)(Keys.Control | Keys.Shift | Keys.F10);
    public const int DefaultHkLayout = (int)(Keys.Control | Keys.Shift | Keys.F8);

    public static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ShowMyTemps");
    private static readonly string FilePath = Path.Combine(Dir, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public Settings Clone() => (Settings)MemberwiseClone();

    /// Değer listesi de kopyalanır; kopyada yapılan değişiklik asıl ayarlara sızmaz.
    public Settings DeepClone()
    {
        var c = (Settings)MemberwiseClone();
        c.Items = Items.Select(i => new OverlayItem { Id = i.Id, On = i.On, Style = i.Style }).ToList();
        return c;
    }

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json)?.Clamp() ?? new();
        }
        catch { }
        return new Settings { IsFirstRun = true, LockRev = 1, UiRev = 5, DecimalDot = true, PercentAfter = true };
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch { }
    }

    /// Görünüm ve veri ayarlarını varsayılana döndürür; konum ve kısayollar korunur.
    public void ResetLooks()
    {
        var d = new Settings();
        Theme = d.Theme; Font = d.Font; Scale = d.Scale; Background = d.Background; Radius = d.Radius;
        Density = d.Density; BarStyle = d.BarStyle; Accent = d.Accent; TextFx = d.TextFx; Border = d.Border;
        LabelColor = d.LabelColor; ValueColor = d.ValueColor; BgColor = d.BgColor; BorderColor = d.BorderColor;
        ValueWeight = d.ValueWeight; ValueSize = d.ValueSize; LabelSize = d.LabelSize; TempSymbol = d.TempSymbol;
        Labels = []; Padding = d.Padding; BorderWidth = d.BorderWidth; Separators = d.Separators;
        GraphLen = d.GraphLen; Opacity = d.Opacity; ShadowStrength = d.ShadowStrength; BarShape = d.BarShape;
        DecimalDot = d.DecimalDot; PercentAfter = d.PercentAfter;
        LabelStyle = d.LabelStyle; Items = DefaultItems(); Arrange = d.Arrange; GridCols = d.GridCols; ShowNames = true;
        PanelStyle = d.PanelStyle; PanelShadow = d.PanelShadow; AccentStrip = d.AccentStrip;
        OverlayAnim = d.OverlayAnim; HotPulse = d.HotPulse; Visibility = d.Visibility;
        CpuWarn = d.CpuWarn; CpuHot = d.CpuHot; GpuWarn = d.GpuWarn; GpuHot = d.GpuHot;
        DiskWarn = d.DiskWarn; DiskHot = d.DiskHot;
        Layout = 0; Horizontal = false; IntervalMs = d.IntervalMs; Fahrenheit = false;
    }

    private Settings Clamp()
    {
        Scale = Math.Clamp(Scale, 75, 200);
        Background = Math.Clamp(Background, 0, 100);
        IntervalMs = Math.Clamp(IntervalMs, 250, 5000);
        Radius = Math.Clamp(Radius, 0, 16);
        Density = Math.Clamp(Density, 0, 2);
        BarStyle = Math.Clamp(BarStyle, 0, 2);
        LabelStyle = Math.Clamp(LabelStyle, 0, 1);
        Arrange = Math.Clamp(Arrange, 0, Layouts.Arrangements.Length - 1);
        GridCols = Math.Clamp(GridCols, 2, 4);
        PanelStyle = Math.Clamp(PanelStyle, 0, 2);
        Visibility = Math.Clamp(Visibility, 0, 1);
        BarShape = Math.Clamp(BarShape, 0, 2);
        TextFx = Math.Clamp(TextFx, 0, 2);
        ValueWeight = Math.Clamp(ValueWeight, 0, 2);
        ValueSize = Math.Clamp(ValueSize, 70, 150);
        LabelSize = Math.Clamp(LabelSize, 70, 150);
        TempSymbol = Math.Clamp(TempSymbol, 0, 1);
        Padding = Math.Clamp(Padding, 50, 200);
        BorderWidth = Math.Clamp(BorderWidth, 1, 2);
        GraphLen = GraphLen is 30 or 60 or 90 ? GraphLen : 90;
        Opacity = Math.Clamp(Opacity, 20, 100);
        ShadowStrength = Math.Clamp(ShadowStrength, 0, 200);
        EdgeMargin = Math.Clamp(EdgeMargin, 0, 64);
        UiScale = UiScale is 90 or 100 or 110 or 125 ? UiScale : 100;
        UiCorners = Math.Clamp(UiCorners, 0, 2);
        AnimSpeed = Math.Clamp(AnimSpeed, 0, 3);
        PreviewBg = Math.Clamp(PreviewBg, 0, 3);
        OverlayTitle = (OverlayTitle ?? "").Trim();
        if (OverlayTitle.Length > 24) OverlayTitle = OverlayTitle[..24];
        LabelColor ??= ""; ValueColor ??= ""; BgColor ??= ""; BorderColor ??= ""; PreviewImage ??= "";
        OpenSections ??= [];
        Labels = (Labels ?? []).Where(kv => !string.IsNullOrWhiteSpace(kv.Value))
            .ToDictionary(kv => kv.Key, kv => kv.Value.Trim().Length > 14 ? kv.Value.Trim()[..14] : kv.Value.Trim());

        // eski sürüm anahtarları
        if (OldShadow == true && TextFx == 0) TextFx = 1;
        if (OldAnimations == false) AnimSpeed = 0;
        OldShadow = null;
        OldAnimations = null;

        // görünüm yenilendi: varsayılan tonu ve Windows vurgusunu bir kez yeni marka renklerine taşı
        if (UiRev < 2)
        {
            if (UiTone is null or "grafit") UiTone = "sicak";
            if (UiAccent is null or "sistem" or "amber") UiAccent = "kehribar";
            UiRev = 2;
        }
        if (UiRev < 4)
        {
            // dil seçimi geldi: ilk açılış İngilizce; marka rengi mor oldu
            Language = "en";
            DecimalDot = PercentAfter = true;
            if (UiAccent is "kehribar") UiAccent = "mor";
        }
        if (UiRev < 3)
        {
            // önizleme zemini: 0 koyu, 1 açık, 2 damalı, 3 resim -> 0 masaüstü, 1 koyu, 2 açık, 3 resim
            PreviewBg = PreviewBg switch { 1 => 2, 2 => 1, _ => PreviewBg };
        }
        if (UiRev < 5 && Items is { Count: > 0 } && Items.All(i => i?.Id != null && i.On == OldDefaultOn(i.Id)))
        {
            // değer seçimi hiç değiştirilmemiş: eski "her şey açık" yerine sade varsayılan
            foreach (var i in Items) i.On = DefaultOn(i.Id);
        }
        UiRev = 5;
        Language = Language == "tr" ? "tr" : "en";
        if (Horizontal && Layout == 0) Layout = 1;
        Horizontal = false;
        Layout = Math.Clamp(Layout, 0, Layouts.All.Length - 1);
        Theme ??= "grafit";
        UiTone ??= "sicak";
        UiAccent = UiAccent switch
        {
            null => "kehribar",
            "mercan" => "kirmizi",
            "nane" => "yesil",
            "okyanus" => "mavi",
            "lavanta" => "mor",
            "limon" or "turuncu" => "kehribar",
            _ => UiAccent,
        };
        Font ??= "";
        Accent ??= "";

        // eski sürüm: overlay varsayılan olarak kilitli olsun (ayar penceresi açıkken zaten taşınabilir)
        if (LockRev < 1) { Locked = true; LockRev = 1; }

        MigrateOldSections();
        NormalizeItems();
        return this;
    }

    private void MigrateOldSections()
    {
        if (OldShowCpu == null && OldShowGpu == null && OldShowRam == null && OldShowDisk == null && OldShowNet == null)
            return;
        bool cpu = OldShowCpu ?? true, gpu = OldShowGpu ?? true, ram = OldShowRam ?? true,
             disk = OldShowDisk ?? true, net = OldShowNet ?? true;
        var on = new Dictionary<string, bool>
        {
            ["cpu.temp"] = cpu, ["cpu.load"] = cpu,
            ["cpu.clock"] = cpu && (OldCpuClock ?? true), ["cpu.power"] = cpu && (OldCpuPower ?? true),
            ["gpu.temp"] = gpu, ["gpu.load"] = gpu,
            ["gpu.clock"] = gpu && (OldGpuClock ?? true), ["gpu.power"] = gpu && (OldGpuPower ?? true),
            ["gpu.vram"] = gpu && (OldGpuVram ?? true), ["gpu.fan"] = gpu && (OldGpuFan ?? true),
            ["ram.load"] = ram, ["ram.used"] = false,
            ["disk.temp"] = disk, ["disk.read"] = disk && (OldDiskRates ?? true), ["disk.write"] = disk && (OldDiskRates ?? true),
            ["net.down"] = net, ["net.up"] = net,
            ["sys.time"] = false,
        };
        Items = DefaultItems();
        foreach (var i in Items) i.On = on.GetValueOrDefault(i.Id);
        OldShowCpu = OldShowGpu = OldShowRam = OldShowDisk = OldShowNet = null;
        OldCpuClock = OldCpuPower = OldGpuClock = OldGpuPower = OldGpuVram = OldGpuFan = OldDiskRates = null;
    }

    /// Bilinmeyen/yinelenen değerleri at, eksik olanları sona (kapalı) ekle.
    private void NormalizeItems()
    {
        Items ??= DefaultItems();
        var seen = new HashSet<string>();
        Items = Items.Where(i => i != null && Metrics.Get(i.Id) != null && seen.Add(i.Id)).ToList();
        // yeni sürümde eklenen değerler varsayılan yerlerine, varsayılan durumlarıyla girsin
        for (int i = 0; i < Metrics.All.Length; i++)
        {
            var m = Metrics.All[i];
            if (seen.Contains(m.Id)) continue;
            Items.Insert(Math.Min(i, Items.Count), new OverlayItem { Id = m.Id, On = DefaultOn(m.Id) });
        }
        foreach (var i in Items) i.Style = Math.Clamp(i.Style, 0, Layouts.Styles.Length - 1);
    }
}
