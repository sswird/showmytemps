namespace ShowMyTemps;

/// Tek tıkla uygulanan hazır overlay tasarımı. Görünümü baştan kurar ama hangi değerlerin
/// açık olduğuna dokunmaz; Özel düzen kullananlar değerlerin biçimini (halka, çubuk...) de ayarlar.
internal sealed record Preset(string Id, string Name, Action<Settings> Set)
{
    public void Apply(Settings s)
    {
        // her tasarım aynı temiz zeminden başlar, sonra kendi farkını ekler
        var d = new Settings();
        s.Font = d.Font;
        s.Radius = d.Radius;
        s.Density = d.Density;
        s.BarStyle = d.BarStyle;
        s.Accent = d.Accent;
        s.TextFx = d.TextFx;
        s.LabelColor = d.LabelColor;
        s.ValueColor = d.ValueColor;
        s.BgColor = d.BgColor;
        s.BorderColor = d.BorderColor;
        s.ValueWeight = d.ValueWeight;
        s.ValueSize = d.ValueSize;
        s.LabelSize = d.LabelSize;
        s.Padding = d.Padding;
        s.BorderWidth = d.BorderWidth;
        s.Separators = d.Separators;
        s.BarShape = d.BarShape;
        s.Border = d.Border;
        s.LabelStyle = d.LabelStyle;
        s.PanelStyle = d.PanelStyle;
        s.PanelShadow = d.PanelShadow;
        s.AccentStrip = d.AccentStrip;
        s.Arrange = d.Arrange;
        s.GridCols = d.GridCols;
        Set(s);
    }

    /// Ayarların bu tasarım uygulanmış kopyası (önizleme ve "şu an bu mu" kontrolü için).
    public Settings Preview(Settings s)
    {
        var c = s.DeepClone();
        Apply(c);
        return c;
    }

    public bool Matches(Settings s)
    {
        var p = Preview(s);
        return p.Layout == s.Layout && p.Theme == s.Theme && p.PanelStyle == s.PanelStyle &&
               p.Background == s.Background && p.Accent == s.Accent && p.Radius == s.Radius &&
               p.Border == s.Border && p.TextFx == s.TextFx && p.AccentStrip == s.AccentStrip &&
               p.LabelColor == s.LabelColor && p.ValueColor == s.ValueColor && p.BgColor == s.BgColor &&
               p.ValueWeight == s.ValueWeight && p.Separators == s.Separators &&
               p.PanelShadow == s.PanelShadow && p.Density == s.Density && p.BarStyle == s.BarStyle &&
               p.Font == s.Font && p.ValueSize == s.ValueSize && p.BarShape == s.BarShape &&
               (s.Layout != Layouts.Custom || (p.Arrange == s.Arrange && (s.Arrange != 3 || p.GridCols == s.GridCols)));
    }
}

internal static class Presets
{
    private static string Mono =>
        Fonts.Exists("Cascadia Mono") ? "Cascadia Mono" : Fonts.Exists("Consolas") ? "Consolas" : "";

    private static void Styles(Settings s, Func<Metric, int> style)
    {
        foreach (var i in s.Items)
            if (Metrics.Get(i.Id) is Metric m) i.Style = style(m);
    }

    public static readonly Preset[] All =
    [
        new("klasik", "Klasik", s =>
        {
            // varsayılan görünüm: ilk açılışta bu seçili görünür
            s.Layout = Layouts.Panel; s.Theme = "grafit"; s.Background = 82;
        }),
        new("cam", "Cam", s =>
        {
            // buzlu cam kartlar: her bileşen ayrı, havada duran bir kart
            s.Layout = Layouts.Cards; s.Theme = "cam"; s.Background = 40; s.PanelStyle = 1; s.Radius = 14; s.TextFx = 1;
        }),
        new("oyun", "Oyun içi", s =>
        {
            // RTSS gibi: saydam, bileşene göre renkli etiketler, konturlu kalın değerler
            s.Layout = Layouts.Custom; s.Arrange = 1; s.Theme = "pist"; s.Background = 0; s.TextFx = 2;
            s.Border = false; s.PanelShadow = false; s.Density = 0; s.BarStyle = 0; s.Accent = "heat";
            s.LabelColor = "groups"; s.ValueWeight = 1;
            Styles(s, _ => 0);
        }),
        new("gosterge", "Göstergeler", s =>
        {
            s.Layout = Layouts.Gauges; s.Theme = "gece"; s.Background = 88; s.PanelStyle = 2; s.Radius = 10;
            s.Accent = "heat";
        }),
        new("halka", "Halkalar", s =>
        {
            s.Layout = Layouts.Custom; s.Arrange = 3; s.GridCols = 3; s.Theme = "okyanus"; s.Background = 76;
            s.PanelStyle = 1; s.Radius = 12; s.Accent = "heat";
            Styles(s, m => m.Kind switch
            {
                MetricKind.Temp or MetricKind.Pct or MetricKind.Vram or MetricKind.Gb => 3,
                MetricKind.Rate or MetricKind.Fps => 2,
                _ => 0,
            });
        }),
        new("neon", "Neon", s =>
        {
            // parlayan dikey çubuklar
            s.Layout = Layouts.VBars; s.Theme = "neon"; s.Background = 86; s.PanelStyle = 2; s.Radius = 12;
        }),
        new("geceyarisi", "Gece yarısı", s =>
        {
            // yazısı içinde ilerleme çubukları
            s.Layout = Layouts.Fill; s.Theme = "gece"; s.Background = 86; s.Radius = 12; s.Border = false;
        }),
        new("buyuk", "Büyük kutular", s =>
        {
            // işlemci ve ekran kartı iki büyük kutuda, altlarında sıcaklık eğrisi
            s.Layout = Layouts.Duo; s.Theme = "grafit"; s.Background = 88; s.Radius = 12; s.Accent = "heat";
        }),
        new("retro", "Retro", s =>
        {
            // eski cihaz ekranı: yedi bölmeli turuncu LCD rakamlar
            s.Layout = Layouts.Digital; s.Theme = "kehribar"; s.Background = 94; s.Radius = 6; s.Font = Mono;
            s.PanelStyle = 2;
        }),
        new("lav", "Lav", s =>
        {
            // ayrı ayrı rozetler, sıcaklığa göre renkli noktalar
            s.Layout = Layouts.Badges; s.Theme = "lav"; s.Background = 90; s.Accent = "heat";
        }),
        new("buz", "Buz", s =>
        {
            // ekran kenarına dayanan dar, ikonlu açık şerit
            s.Layout = Layouts.Dock; s.Theme = "kar"; s.Background = 92; s.Radius = 14; s.LabelColor = "groups";
        }),
        new("kizil", "Kızıl", s =>
        {
            // değerlerin arkasında son okumaların dalgası
            s.Layout = Layouts.Waves; s.Theme = "pist"; s.Background = 88; s.Radius = 8;
        }),
        new("grafik", "Grafikler", s =>
        {
            s.Layout = Layouts.Graph; s.Theme = "murdum"; s.Background = 86; s.Radius = 8;
        }),
        new("terminal", "Terminal", s =>
        {
            s.Layout = Layouts.Terminal; s.Theme = "fosfor"; s.Background = 92; s.Font = Mono; s.Radius = 3;
        }),
        new("mono", "Mono", s =>
        {
            // renksiz, iri ve ince rakamlar
            s.Layout = Layouts.Poster; s.Theme = "grafit"; s.Background = 84; s.Accent = "#E6E6E6";
            s.LabelColor = "#9A9A9A"; s.Radius = 4; s.Border = false;
        }),
        new("turnuva", "Turnuva", s =>
        {
            // yarışma ekranı gibi: sıkı, yüksek kontrast, renkli etiketler, kalın sayılar
            s.Layout = Layouts.Compact; s.Theme = "kontrast"; s.Background = 72; s.ValueWeight = 1;
            s.LabelColor = "groups"; s.Radius = 4; s.Density = 0;
        }),
        new("acik", "Açık", s =>
        {
            s.Layout = Layouts.Strip; s.Theme = "kagit"; s.Background = 94; s.Radius = 8; s.AccentStrip = true;
        }),
        new("serit", "İnce şerit", s =>
        {
            s.Layout = Layouts.Mini; s.Theme = "cam"; s.Background = 0; s.TextFx = 2; s.Border = false;
            s.PanelShadow = false; s.LabelColor = "groups"; s.ValueWeight = 1;
        }),
        new("gizli", "Gizli", s =>
        {
            // oyunda göze batmayan: etiketsiz, renkli noktalı küçük liste
            s.Layout = Layouts.Dots; s.Theme = "grafit"; s.Background = 0; s.TextFx = 1; s.ValueColor = "#D2D2D2";
            s.ValueSize = 90; s.Border = false; s.PanelShadow = false;
        }),
        new("minimal", "Minimal", s =>
        {
            s.Layout = Layouts.TempsOnly; s.Theme = "cam"; s.Background = 0; s.TextFx = 2; s.Border = false;
            s.PanelShadow = false; s.ValueColor = "heat";
        }),
    ];

    public static int IndexOf(string id) => Math.Max(0, Array.FindIndex(All, p => p.Id == id));
}
