using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static ShowMyTemps.Lang;

namespace ShowMyTemps;

/// Windows 11 settings-style window: menu on the left, cards on the right. Look and colors come from WPF's Fluent theme.
sealed class MainWindow : Window
{
    readonly App _app;
    readonly ListBox _nav = new() { Background = Brushes.Transparent, BorderThickness = new(0), Margin = new(8, 12, 4, 8) };
    readonly ContentControl _page = new() { Focusable = false };
    Action? _onReading;                  // refreshes the open page with new values
    readonly List<Action> _sync = [];    // pulls settings changed elsewhere (hotkey, tray) back into the controls
    bool _syncing;

    Settings S => _app.Settings;

    public MainWindow(App app)
    {
        _app = app;
        Title = "ShowMyTemps";
        Icon = BitmapFrame.Create(typeof(App).Assembly.GetManifestResourceStream("app.ico")!);
        (Width, Height, MinWidth, MinHeight) = (1040, 720, 720, 480);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid();
        root.ColumnDefinitions.Add(new() { Width = new(210) });
        root.ColumnDefinitions.Add(new());
        Grid.SetColumn(_page, 1);
        root.Children.Add(_nav);
        root.Children.Add(_page);
        Content = root;

        _nav.ItemContainerStyle = (Style)_app.FindResource("NavItem");
        _nav.SelectionChanged += (_, _) => { if (_nav.SelectedIndex >= 0) OpenPage(_nav.SelectedIndex); };
        Rebuild();

        _app.Updated += OnUpdated;
        Closed += (_, _) => _app.Updated -= OnUpdated;
    }

    void OnUpdated() { if (WindowState != WindowState.Minimized) _onReading?.Invoke(); }

    public void Rebuild()
    {
        int at = Math.Max(0, _nav.SelectedIndex);
        _nav.Items.Clear();
        foreach (var (icon, name) in new[]
        {
            ("\uE80F", L("Overview", "Genel bakış")), ("\uE7F4", "Overlay"), ("\uE9D5", L("Values", "Değerler")),
            ("\uE9D9", L("All sensors", "Tüm sensörler")), ("\uE713", L("Settings", "Ayarlar")),
        })
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal };
            item.Children.Add(Glyph(icon, 16));
            item.Children.Add(new TextBlock { Text = name, Margin = new(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            AutomationProperties.SetName(item, name);
            _nav.Items.Add(item);
        }
        _nav.SelectedIndex = at;
    }

    void OpenPage(int i)
    {
        _sync.Clear();
        _onReading = null;
        _app.Hub.Everything = i == 3;
        _app.Overlay.Movable = false;
        _page.Content = i switch { 0 => Overview(), 1 => OverlayPage(), 2 => ValuesPage(), 3 => SensorsPage(), _ => SettingsPage() };
        _onReading?.Invoke();
        _app.Hub.Poke();
    }

    public void Sync()
    {
        _syncing = true;
        foreach (var a in _sync) a();
        _syncing = false;
    }

    // ================= building blocks =================

    TextBlock Glyph(string g, double size) => new()
    {
        Text = g, FontSize = size, FontFamily = (FontFamily)_app.FindResource("Icons"), VerticalAlignment = VerticalAlignment.Center,
    };

    static TextBlock Words(string text, double size = 14, bool dim = false, bool bold = false)
    {
        var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
        t.SetResourceReference(TextBlock.ForegroundProperty, dim ? "TextFillColorSecondaryBrush" : "TextFillColorPrimaryBrush");
        return t;
    }

    (ScrollViewer View, StackPanel Body) Page(string title)
    {
        var body = new StackPanel { Margin = new(28, 20, 28, 28), MaxWidth = 860 };
        var head = Words(title, 28, bold: true);
        head.Margin = new(0, 0, 0, 16);
        body.Children.Add(head);
        return (new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, body);
    }

    static void Section(Panel p, string title)
    {
        var t = Words(title, 14, bold: true);
        t.Margin = new(1, 18, 0, 8);
        p.Children.Add(t);
    }

    Border Card(UIElement content) => new() { Style = (Style)_app.FindResource("Card"), Child = content };

    void Row(Panel p, string? icon, string title, string? about, FrameworkElement control)
    {
        var g = new Grid { MinHeight = 32 };
        g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new());
        g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        if (icon != null)
        {
            var i = Glyph(icon, 18);
            i.Margin = new(2, 0, 18, 0);
            g.Children.Add(i);
        }
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 16, 0) };
        text.Children.Add(Words(title));
        if (about != null) text.Children.Add(Words(about, 12, dim: true));
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        control.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(control, title);
        Grid.SetColumn(control, 2);
        g.Children.Add(control);
        p.Children.Add(Card(g));
    }

    void Switch(Panel p, string? icon, string title, string? about, Func<bool> get, Action<bool> set)
    {
        var c = new CheckBox { Style = (Style)_app.FindResource("Switch"), IsChecked = get() };
        void On(object _, RoutedEventArgs __) { if (_syncing) return; set(c.IsChecked == true); _app.Changed(); }
        c.Checked += On;
        c.Unchecked += On;
        _sync.Add(() => c.IsChecked = get());
        Row(p, icon, title, about, c);
    }

    void Choice(Panel p, string? icon, string title, string? about, string[] items, Func<int> get, Action<int> set)
    {
        var c = new ComboBox { ItemsSource = items, SelectedIndex = get(), MinWidth = 150 };
        c.SelectionChanged += (_, _) => { if (_syncing || c.SelectedIndex < 0) return; set(c.SelectedIndex); _app.Changed(); };
        _sync.Add(() => c.SelectedIndex = get());
        Row(p, icon, title, about, c);
    }

    void Range(Panel p, string? icon, string title, int min, int max, int step, string unit, Func<int> get, Action<int> set)
    {
        var box = new StackPanel { Orientation = Orientation.Horizontal };
        var label = Words(get() + unit, 14, dim: true);
        (label.Width, label.TextAlignment, label.VerticalAlignment) = (52, TextAlignment.Right, VerticalAlignment.Center);
        var s = new Slider { Minimum = min, Maximum = max, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 2, Value = get(), Width = 190, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(s, title);
        s.ValueChanged += (_, e) => { set((int)e.NewValue); label.Text = (int)e.NewValue + unit; _app.Changed(); };
        box.Children.Add(s);
        box.Children.Add(label);
        Row(p, icon, title, null, box);
    }

    Button Button(string text, Action click)
    {
        var b = new Button { Content = text, MinWidth = 110 };
        b.Click += (_, _) => click();
        return b;
    }

    // ================= pages =================

    ScrollViewer Overview()
    {
        var (view, body) = Page(L("Overview", "Genel bakış"));
        var error = Words("", 14);
        error.Visibility = Visibility.Collapsed;
        body.Children.Add(error);
        var cards = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new(0, 0, -8, 0) };
        view.SizeChanged += (_, e) => cards.Columns = e.NewSize.Width < 620 ? 1 : 2;
        body.Children.Add(cards);

        var updates = new List<Action>();
        foreach (var group in Metrics.Groups.Where(g => g != "sys"))
        {
            var items = Metrics.All.Where(m => m.Group == group).ToList();
            var stack = new StackPanel();
            var head = new DockPanel();
            var device = Words("", 12, dim: true);
            (device.TextTrimming, device.TextWrapping, device.VerticalAlignment) = (TextTrimming.CharacterEllipsis, TextWrapping.NoWrap, VerticalAlignment.Center);
            DockPanel.SetDock(device, Dock.Right);
            head.Children.Add(device);
            head.Children.Add(Words(Metrics.GroupName(group), 14, bold: true));
            stack.Children.Add(head);
            var big = Words("–", 30, bold: true);
            big.Margin = new(0, 4, 0, 0);
            stack.Children.Add(big);
            var graph = new Graph(_app, items[0]) { Height = 52, Margin = new(0, 4, 0, 10) };
            stack.Children.Add(graph);
            var rest = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
            var values = items.Skip(1).Select(m =>
            {
                var cell = new StackPanel { Margin = new(0, 0, 4, 6) };
                var v = Words("–", 14);
                cell.Children.Add(Words(m.Name, 12, dim: true));
                cell.Children.Add(v);
                rest.Children.Add(cell);
                return (m, v);
            }).ToList();
            stack.Children.Add(rest);
            var card = Card(stack);
            card.Margin = new(0, 0, 8, 8);
            cards.Children.Add(card);

            updates.Add(() =>
            {
                string Show(Metric m) { var (n, u) = Metrics.Format(m, _app.Last[m.Id], S.Fahrenheit); return n + u; }
                big.Text = Show(items[0]);
                device.Text = group switch
                {
                    "cpu" => _app.Last.CpuName,
                    "gpu" => _app.Last.GpuName,
                    "fps" when _app.Last["fps"] == null => L("No game in front", "Önde oyun yok"),
                    _ => "",
                };
                foreach (var (m, v) in values) v.Text = Show(m);
                graph.InvalidateVisual();
            });
        }
        _onReading = () =>
        {
            error.Visibility = _app.Last.Error == null ? Visibility.Collapsed : Visibility.Visible;
            error.Text = L("Sensors could not be read: ", "Sensörler okunamadı: ") + _app.Last.Error;
            foreach (var u in updates) u();
        };
        return view;
    }

    ScrollViewer OverlayPage()
    {
        var (view, body) = Page("Overlay");
        var preview = new OverlayView { HorizontalAlignment = HorizontalAlignment.Center };
        var stage = new Border
        {
            CornerRadius = new(6), Padding = new(16), Height = 250, Margin = new(0, 0, 0, 12), ClipToBounds = true,
            Background = new LinearGradientBrush(Color.FromRgb(0x3A, 0x5A, 0x7E), Color.FromRgb(0x8A, 0x6E, 0x8C), 35),
            Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = preview },
        };
        body.Children.Add(stage);

        var list = new ListBox { Background = Brushes.Transparent, BorderThickness = new(0), Padding = new(0), ItemContainerStyle = (Style)_app.FindResource("DesignItem") };
        list.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        // the page scrolls, not the list
        list.PreviewMouseWheel += (_, e) => { e.Handled = true; view.ScrollToVerticalOffset(view.VerticalOffset - e.Delta); };
        var thumbs = new List<OverlayView>();
        for (int i = 0; i < OverlayView.DesignCount; i++)
        {
            var v = new OverlayView();
            thumbs.Add(v);
            var (en, tr) = OverlayView.Designs[i];
            var tile = new StackPanel { Width = 140 };
            tile.Children.Add(new Border
            {
                Height = 84, CornerRadius = new(4), Padding = new(8), Background = stage.Background,
                Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = v },
            });
            var name = Words(L(en, tr), 12);
            name.Margin = new(2, 6, 0, 0);
            tile.Children.Add(name);
            AutomationProperties.SetName(tile, L(en, tr));
            list.Items.Add(tile);
        }
        list.SelectedIndex = S.Design;
        list.SelectionChanged += (_, _) => { if (_syncing || list.SelectedIndex < 0) return; S.Design = list.SelectedIndex; _app.Changed(); Draw(); };
        _sync.Add(() => { list.SelectedIndex = S.Design; Draw(); });
        body.Children.Add(list);

        void Draw()
        {
            bool live = _app.Last.Values.Count > 0;
            // no game is in front while this window is, so FPS would always be missing from the preview
            var r = live ? new Reading { Values = new(_app.Last.Values), CpuName = _app.Last.CpuName, GpuName = _app.Last.GpuName, VramTotal = _app.Last.VramTotal, RamTotal = _app.Last.RamTotal } : OverlayView.Sample;
            if (live) foreach (var id in new[] { "fps", "fps.low", "frametime" }) r.Values.TryAdd(id, OverlayView.Sample[id]!.Value);
            preview.Show(S, r, live ? _app.History : OverlayView.SampleHistory);
        }
        void Restyle()
        {
            for (int i = 0; i < thumbs.Count; i++) thumbs[i].Show(new Settings { LightOverlay = S.LightOverlay, Accent = S.Accent, HeatColors = S.HeatColors, Opacity = S.Opacity, Radius = S.Radius, Items = ["fps", "cpu.temp", "cpu.load", "gpu.temp", "gpu.load"] }, OverlayView.Sample, OverlayView.SampleHistory, i);
            Draw();
        }
        Restyle();
        _onReading = Draw;

        Section(body, L("Visibility", "Görünürlük"));
        Switch(body, "\uE7B3", L("Show overlay", "Overlay'i göster"), null, () => S.Shown, v => S.Shown = v);
        Switch(body, "\uE740", L("Only over fullscreen apps", "Sadece tam ekran uygulamalarda"), null, () => S.FullscreenOnly, v => S.FullscreenOnly = v);

        Section(body, L("Look", "Görünüm"));
        Choice(body, "\uE793", L("Background", "Arka plan"), null, [L("Dark", "Koyu"), L("Light", "Açık")], () => S.LightOverlay ? 1 : 0, v => { S.LightOverlay = v == 1; Restyle(); });
        string[] colors = ["", "#4CC2FF", "#9B6CFF", "#F062A6", "#FF6B5E", "#F5A623", "#5FC98B", "#E6E6E6"];
        Choice(body, "\uE790", L("Accent color", "Vurgu rengi"), null,
            [L("Windows color", "Windows rengi"), L("Blue", "Mavi"), L("Purple", "Mor"), L("Pink", "Pembe"), L("Red", "Kırmızı"), L("Orange", "Turuncu"), L("Green", "Yeşil"), L("White", "Beyaz")],
            () => Math.Max(0, Array.IndexOf(colors, S.Accent)), v => { S.Accent = colors[v]; Restyle(); });
        Switch(body, "\uE9CA", L("Color bars by value", "Çubukları değere göre renklendir"), L("Green when low, red when high", "Düşükken yeşil, yüksekken kırmızı"), () => S.HeatColors, v => { S.HeatColors = v; Restyle(); });
        Range(body, "\uE8A3", L("Size", "Boyut"), 60, 250, 5, "%", () => S.Scale, v => S.Scale = v);
        Range(body, "\uE7F8", L("Background opacity", "Arka plan opaklığı"), 0, 100, 5, "%", () => S.Opacity, v => { S.Opacity = v; Restyle(); });
        Range(body, "\uE746", L("Corner radius", "Köşe yuvarlaklığı"), 0, 20, 1, " px", () => S.Radius, v => { S.Radius = v; Restyle(); });

        Section(body, L("Position", "Konum"));
        var corners = new WrapPanel();
        foreach (var (text, right, bottom) in new[] { (L("Top left", "Sol üst"), false, false), (L("Top right", "Sağ üst"), true, false), (L("Bottom left", "Sol alt"), false, true), (L("Bottom right", "Sağ alt"), true, true) })
        {
            var b = Button(text, () => { (S.AnchorRight, S.AnchorBottom, S.OffsetX, S.OffsetY) = (right, bottom, 12, 12); _app.Changed(); _app.Overlay.Place(); });
            (b.MinWidth, b.Margin) = (90, new(4, 2, 0, 2));
            corners.Children.Add(b);
        }
        Row(body, "\uE8B9", L("Move to corner", "Köşeye taşı"), null, corners);
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length > 1)
            Choice(body, "\uE7F4", L("Monitor", "Ekran"), null, [.. screens.Select((x, i) => $"{i + 1} ({x.Bounds.Width} × {x.Bounds.Height})")],
                () => Math.Max(0, Array.FindIndex(screens, x => S.Monitor == "" ? x.Primary : x.DeviceName == S.Monitor)), v => { S.Monitor = screens[v].DeviceName; _app.Overlay.Place(); });
        var drag = new CheckBox { Style = (Style)_app.FindResource("Switch") };
        drag.Checked += (_, _) => { _app.Overlay.Movable = true; _app.Overlay.Refresh(); };
        drag.Unchecked += (_, _) => { _app.Overlay.Movable = false; _app.Overlay.Refresh(); };
        Row(body, "\uE7C2", L("Drag with the mouse", "Fareyle sürükle"), L("Turns off when you leave this page", "Bu sayfadan çıkınca kapanır"), drag);
        return view;
    }

    ScrollViewer ValuesPage()
    {
        var (view, body) = Page(L("Values", "Değerler"));
        body.Children.Add(Words(L("Choose what the overlay shows. The first value of each group is drawn largest.", "Overlay'de ne görüneceğini seç. Her grubun ilk değeri en büyük çizilir."), 14, dim: true));
        var live = new List<(Metric M, TextBlock T)>();
        foreach (var group in Metrics.Groups)
        {
            Section(body, Metrics.GroupName(group));
            foreach (var m in Metrics.All.Where(m => m.Group == group))
            {
                Switch(body, null, m.Name, "–", () => S.Items.Contains(m.Id), on => { if (on) S.Items.Add(m.Id); else S.Items.Remove(m.Id); });
                var texts = (StackPanel)((Grid)((Border)body.Children[^1]).Child).Children[0];
                live.Add((m, (TextBlock)texts.Children[1]));
            }
            if (group != "fps") continue;
            var note = Words(_app.Hub.Fps.Error is { } err ? L("FPS cannot be measured: ", "FPS ölçülemiyor: ") + err
                : L("Works with DirectX 9–12 games. Vulkan and OpenGL games show no FPS.", "DirectX 9–12 oyunlarında çalışır. Vulkan ve OpenGL oyunlarında FPS görünmez."), 12, dim: true);
            note.Margin = new(1, 4, 0, 0);
            body.Children.Add(note);
        }
        _onReading = () =>
        {
            foreach (var (m, t) in live) { var (n, u) = Metrics.Format(m, _app.Last[m.Id], S.Fahrenheit); t.Text = n + u; }
        };
        return view;
    }

    Grid SensorsPage()
    {
        var g = new Grid { Margin = new(28, 20, 28, 20) };
        g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        g.RowDefinitions.Add(new());
        g.Children.Add(Words(L("All sensors", "Tüm sensörler"), 28, bold: true));
        var search = new TextBox { Margin = new(0, 14, 0, 10), MaxWidth = 320, MinWidth = 240, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = L("Search", "Ara") };
        AutomationProperties.SetName(search, L("Search", "Ara"));
        Grid.SetRow(search, 1);
        g.Children.Add(search);

        var rows = new ObservableCollection<SensorVm>();
        var shown = CollectionViewSource.GetDefaultView(rows);
        shown.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SensorVm.Hardware)));
        shown.Filter = o => search.Text.Length == 0 || ((SensorVm)o).Key.Contains(search.Text, StringComparison.CurrentCultureIgnoreCase);
        search.TextChanged += (_, _) => shown.Refresh();

        var columns = new GridView();
        foreach (var (title, path, width) in new[] { (L("Sensor", "Sensör"), nameof(SensorVm.Name), 260), (L("Type", "Tür"), nameof(SensorVm.Type), 110), (L("Value", "Değer"), nameof(SensorVm.Value), 90), (L("Lowest", "En düşük"), nameof(SensorVm.Min), 90), (L("Highest", "En yüksek"), nameof(SensorVm.Max), 90) })
            columns.Columns.Add(new() { Header = title, Width = width, DisplayMemberBinding = new Binding(path) });
        var list = new ListView { ItemsSource = shown, View = columns };
        var heading = new FrameworkElementFactory(typeof(TextBlock));
        heading.SetBinding(TextBlock.TextProperty, new Binding("Name"));
        heading.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        heading.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 14, 0, 4));
        list.GroupStyle.Add(new GroupStyle { HeaderTemplate = new DataTemplate { VisualTree = heading } });
        VirtualizingPanel.SetIsVirtualizingWhenGrouping(list, true);
        Grid.SetRow(list, 2);
        g.Children.Add(list);

        _onReading = () =>
        {
            if (_app.Last.All.Count == 0) return;
            // update in place: replacing the list would lose the scroll position every second
            if (rows.Count != _app.Last.All.Count || !rows.Zip(_app.Last.All).All(p => p.First.Key == SensorVm.KeyOf(p.Second)))
            {
                rows.Clear();
                foreach (var r in _app.Last.All) rows.Add(new SensorVm(r));
            }
            else for (int i = 0; i < rows.Count; i++) rows[i].Set(_app.Last.All[i]);
        };
        return g;
    }

    ScrollViewer SettingsPage()
    {
        var (view, body) = Page(L("Settings", "Ayarlar"));
        Section(body, L("General", "Genel"));
        // rebuilding the window inside its own event would pull the control away from under it
        Choice(body, "\uF2B7", L("Language", "Dil"), null, ["English", "Türkçe"], () => S.Language == "tr" ? 1 : 0, v => Dispatcher.BeginInvoke(() => _app.SetLanguage(v == 1 ? "tr" : "en")));
        string[] themes = ["System", "Light", "Dark"];
        Choice(body, "\uE771", L("App theme", "Uygulama teması"), null, [L("Same as Windows", "Windows ile aynı"), L("Light", "Açık"), L("Dark", "Koyu")], () => Array.IndexOf(themes, S.AppTheme), v => { S.AppTheme = themes[v]; _app.ApplyTheme(); });
        Choice(body, "\uE9CA", L("Temperature unit", "Sıcaklık birimi"), null, ["°C", "°F"], () => S.Fahrenheit ? 1 : 0, v => S.Fahrenheit = v == 1);
        int[] speeds = [500, 1000, 2000];
        Choice(body, "\uE916", L("Update every", "Yenileme aralığı"), null, [L("0.5 seconds", "0,5 saniye"), L("1 second", "1 saniye"), L("2 seconds", "2 saniye")], () => Math.Max(0, Array.FindIndex(speeds, x => x >= S.IntervalMs)), v => S.IntervalMs = speeds[v]);

        Section(body, L("Startup", "Başlangıç"));
        var auto = new CheckBox { Style = (Style)_app.FindResource("Switch"), IsEnabled = false };
        Row(body, "\uE7E8", L("Start with Windows", "Windows ile başlat"), null, auto);
        Task.Run(Autostart.IsEnabled).ContinueWith(t =>
        {
            auto.IsChecked = t.Result;
            auto.IsEnabled = true;
            async void On(object _, RoutedEventArgs __)
            {
                bool want = auto.IsChecked == true;
                auto.IsEnabled = false;
                if (!await Task.Run(() => Autostart.Set(want)))
                {
                    auto.Checked -= On; auto.Unchecked -= On;
                    auto.IsChecked = !want;
                    auto.Checked += On; auto.Unchecked += On;
                    MessageBox.Show(this, L("Windows refused to change the startup task.", "Windows başlangıç görevini değiştirmeye izin vermedi."), "ShowMyTemps");
                }
                auto.IsEnabled = true;
            }
            auto.Checked += On;
            auto.Unchecked += On;
        }, TaskScheduler.FromCurrentSynchronizationContext());
        Switch(body, "\uE73F", L("Start in the tray", "Tepside başlat"), L("The window stays closed", "Pencere kapalı kalır"), () => S.StartHidden, v => S.StartHidden = v);

        Section(body, L("Temperature limits", "Sıcaklık sınırları"));
        Switch(body, "\uEA8F", L("Notify me when something is too hot", "Çok ısınınca bildir"), null, () => S.Alerts, v => S.Alerts = v);
        foreach (var group in S.Limits.Keys.Where(k => Metrics.Groups.Contains(k)).ToList())
        {
            var pair = new StackPanel { Orientation = Orientation.Horizontal };
            TextBox Limit(int i, string name)
            {
                var t = new TextBox { Text = S.Limits[group][i].ToString(), Width = 64, Margin = new(6, 0, 12, 0), MaxLength = 3 };
                AutomationProperties.SetName(t, $"{Metrics.GroupName(group)} {name}");
                t.LostFocus += (_, _) =>
                {
                    var l = (int[])S.Limits[group].Clone();
                    if (int.TryParse(t.Text, out int v) && v is >= 30 and <= 120) l[i] = v;
                    if (l[0] < l[1]) { S.Limits[group] = l; _app.Changed(); }
                    t.Text = S.Limits[group][i].ToString(); // anything invalid goes back to the old value
                };
                return t;
            }
            foreach (var (i, name) in new[] { (0, L("Warm", "Ilık")), (1, L("Hot", "Sıcak")) })
            {
                var w = Words(name, 12, dim: true);
                w.VerticalAlignment = VerticalAlignment.Center;
                pair.Children.Add(w);
                pair.Children.Add(Limit(i, name));
            }
            Row(body, null, Metrics.GroupName(group), "°C", pair);
        }

        Section(body, L("Shortcuts", "Kısayollar"));
        var names = new[] { L("Show / hide overlay", "Overlay'i göster / gizle"), L("Allow dragging", "Sürüklemeye izin ver"), L("Next design", "Sonraki tasarım") };
        for (int k = 0; k < 3; k++)
        {
            int i = k;
            var t = new TextBox { IsReadOnly = true, Width = 190, Text = KeyText(i) };
            t.GotKeyboardFocus += (_, _) => t.Text = L("Press keys…", "Tuşlara bas…");
            t.LostKeyboardFocus += (_, _) => t.Text = KeyText(i);
            t.PreviewKeyDown += (_, e) =>
            {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Tab) return; // keep keyboard navigation working
                e.Handled = true;
                if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return;
                var mods = Keyboard.Modifiers;
                if (key == Key.Escape) { Keyboard.ClearFocus(); return; }
                if (key is Key.Back or Key.Delete) S.Hotkeys[i] = 0;
                // a bare letter would swallow normal typing everywhere
                else if ((mods & (ModifierKeys.Control | ModifierKeys.Alt)) == 0 && key is < Key.F1 or > Key.F24) return;
                else S.Hotkeys[i] = KeyInterop.VirtualKeyFromKey(key) | (mods.HasFlag(ModifierKeys.Shift) ? 0x10000 : 0) | (mods.HasFlag(ModifierKeys.Control) ? 0x20000 : 0) | (mods.HasFlag(ModifierKeys.Alt) ? 0x40000 : 0);
                _app.RegisterHotkeys();
                _app.Changed();
                Keyboard.ClearFocus();
            };
            Row(body, null, names[i], i == 0 ? L("Click the box and press the keys. Backspace removes it.", "Kutuya tıkla ve tuşlara bas. Backspace kaldırır.") : null, t);
        }

        Section(body, L("About", "Hakkında"));
        Row(body, "\uE946", "ShowMyTemps " + typeof(App).Assembly.GetName().Version!.ToString(3), null,
            Button(L("Settings folder", "Ayar klasörü"), () => System.Diagnostics.Process.Start("explorer.exe", $"\"{Settings.Dir}\"")));
        Row(body, "\uE8BB", L("Quit", "Kapat"), L("Also closes the overlay", "Overlay'i de kapatır"), Button(L("Quit", "Kapat"), _app.Quit));
        return view;
    }

    string KeyText(int i)
    {
        int k = S.Hotkeys[i];
        if (k == 0) return L("None", "Yok");
        string text = ((k & 0x20000) != 0 ? "Ctrl+" : "") + ((k & 0x40000) != 0 ? "Alt+" : "") + ((k & 0x10000) != 0 ? "Shift+" : "") + KeyInterop.KeyFromVirtualKey(k & 0xFFFF);
        return _app.HotkeyOk[i] ? text : text + L(" (in use)", " (kullanımda)");
    }
}

/// History line on the overview page, in the Windows accent color.
sealed class Graph(App app, Metric m) : FrameworkElement
{
    protected override void OnRender(DrawingContext dc) =>
        OverlayView.Graph(dc, new Rect(RenderSize), app.History[m.Id], m, (Brush)FindResource("AccentFillColorDefaultBrush"));
}

sealed class SensorVm : INotifyPropertyChanged
{
    public string Hardware { get; }
    public string Name { get; }
    public string Type { get; }
    public string Value { get; private set; } = "";
    public string Min { get; private set; } = "";
    public string Max { get; private set; } = "";
    public string Key { get; }
    public event PropertyChangedEventHandler? PropertyChanged;

    public static string KeyOf(SensorRow r) => $"{r.Hardware} {r.Type} {r.Name}";

    public SensorVm(SensorRow r)
    {
        (Hardware, Name, Type, Key) = (r.Hardware, r.Name, r.Type, KeyOf(r));
        Set(r);
    }

    public void Set(SensorRow r)
    {
        static string F(float? v) => v?.ToString("0.##", CultureInfo.InvariantCulture) ?? "–";
        (Value, Min, Max) = (F(r.Value), F(r.Min), F(r.Max));
        PropertyChanged?.Invoke(this, new(null)); // null: all properties
    }
}
