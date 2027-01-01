using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static ShowMyTemps.Lang;

namespace ShowMyTemps;

/// Windows 11 settings-style window: menu on the left, cards on the right. Look and colors come from WPF's Fluent theme.
sealed partial class MainWindow : Window
{
    readonly App _app;
    public readonly ListBox Nav = new() { Background = Brushes.Transparent, BorderThickness = new(0), Margin = new(8, 12, 4, 8) };
    readonly Border _footer = new() { Margin = new(22, 0, 12, 14) };
    readonly ContentControl _page = new() { Focusable = false };
    Action? _onReading;                  // refreshes the open page with new values
    Action? _onChanged;                  // redraws the preview after a setting changed
    Action? _reopen;                     // shows the open tab again after the design changed elsewhere (hotkey, tray)
    CheckBox? _toggle;

    Settings S => _app.Settings;

    public MainWindow(App app)
    {
        _app = app;
        Title = "ShowMyTemps";
        Icon = BitmapFrame.Create(typeof(App).Assembly.GetManifestResourceStream("app.ico")!);
        (Width, Height, MinWidth, MinHeight) = (1120, 800, 760, 560);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid();
        root.ColumnDefinitions.Add(new() { Width = new(210) });
        root.ColumnDefinitions.Add(new());
        Grid.SetColumn(_page, 1);
        var side = new DockPanel();
        DockPanel.SetDock(_footer, Dock.Bottom);
        side.Children.Add(_footer);
        side.Children.Add(Nav);
        root.Children.Add(side);
        root.Children.Add(_page);
        if (S.Welcomed) Content = root;
        else Content = Welcome(() => { S.Welcomed = true; _app.Changed(); Content = root; Rebuild(); });

        Nav.ItemContainerStyle = (Style)_app.FindResource("NavItem");
        Nav.SelectionChanged += (_, _) => { if (Nav.SelectedIndex >= 0) OpenPage(Nav.SelectedIndex); };
        Rebuild();

        _app.Updated += OnUpdated;
        Closed += (_, _) => _app.Updated -= OnUpdated;
    }

    void OnUpdated() { if (WindowState != WindowState.Minimized) _onReading?.Invoke(); }

    public void Rebuild()
    {
        int at = Math.Max(0, Nav.SelectedIndex);
        Nav.Items.Clear();
        foreach (var (icon, name) in new[]
        {
            ("\uE80F", L("Overview", "Genel bakış")), ("\uE7F4", "Overlay"),
            ("\uE9D9", L("All sensors", "Tüm sensörler")), ("\uE713", L("Settings", "Ayarlar")),
        })
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal };
            item.Children.Add(Glyph(icon, 16));
            item.Children.Add(new TextBlock { Text = name, Margin = new(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            AutomationProperties.SetName(item, name);
            Nav.Items.Add(item);
        }
        Nav.SelectedIndex = at;

        // the one switch people need most, reachable from every page
        var foot = new DockPanel();
        _toggle = new CheckBox { Style = (Style)_app.FindResource("Switch"), IsChecked = S.Shown };
        AutomationProperties.SetName(_toggle, L("Show overlay", "Overlay'i göster"));
        _toggle.Click += (_, _) => { S.Shown = _toggle.IsChecked == true; Changed(); };
        DockPanel.SetDock(_toggle, Dock.Right);
        foot.Children.Add(_toggle);
        var words = Words("Overlay");
        words.VerticalAlignment = VerticalAlignment.Center;
        foot.Children.Add(words);
        _footer.Child = foot;
    }

    void OpenPage(int i)
    {
        _onReading = _onChanged = _reopen = null;
        _app.Hub.Everything = i == 2;
        _app.Overlay.Movable = false;
        _page.Content = i switch { 0 => Overview(), 1 => OverlayPage(), 2 => SensorsPage(), _ => SettingsPage() };
        _onReading?.Invoke();
        _app.Hub.Poke();
    }

    /// Settings were changed from outside the window.
    public void Sync()
    {
        if (_toggle != null) _toggle.IsChecked = S.Shown;
        _reopen?.Invoke();
    }

    void Changed()
    {
        _app.Changed();
        _onChanged?.Invoke();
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
        void On(object _, RoutedEventArgs __) { set(c.IsChecked == true); Changed(); }
        c.Checked += On;
        c.Unchecked += On;
        Row(p, icon, title, about, c);
    }

    void Choice(Panel p, string? icon, string title, string? about, string[] items, Func<int> get, Action<int> set)
    {
        var c = new ComboBox { ItemsSource = items, SelectedIndex = get(), MinWidth = 150 };
        c.SelectionChanged += (_, _) => { if (c.SelectedIndex < 0) return; set(c.SelectedIndex); Changed(); };
        Row(p, icon, title, about, c);
    }

    void Range(Panel p, string? icon, string title, int min, int max, int step, string unit, Func<int> get, Action<int> set)
    {
        var box = new StackPanel { Orientation = Orientation.Horizontal };
        var label = Words(get() + unit, 14, dim: true);
        (label.Width, label.TextAlignment, label.VerticalAlignment) = (52, TextAlignment.Right, VerticalAlignment.Center);
        var s = new Slider { Minimum = min, Maximum = max, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 2, Value = get(), Width = 190, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(s, title);
        s.ValueChanged += (_, e) => { set((int)e.NewValue); label.Text = (int)e.NewValue + unit; Changed(); };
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

    static readonly Brush Plate = new SolidColorBrush(Color.FromRgb(0x5A, 0x60, 0x66));

    (StackPanel Tile, OverlayView View) Tile(int design)
    {
        var v = new OverlayView();
        var tile = new StackPanel { Width = 184 };
        tile.Children.Add(new Border { Height = 112, CornerRadius = new(4), Padding = new(9), Background = Plate, Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = v } });
        var name = Words(OverlayView.Designs[design].Name, 12);
        name.Margin = new(2, 6, 0, 0);
        tile.Children.Add(name);
        AutomationProperties.SetName(tile, OverlayView.Designs[design].Name);
        Thumb(v, design);
        return (tile, v);
    }

    /// Thumbnails all show the same few values in the user's own colors, so the designs are what differs.
    void Thumb(OverlayView v, int design) => v.Show(new Settings { Looks = S.Looks, Names = S.Names, Items = ["fps", "cpu.temp", "cpu.load", "gpu.temp", "gpu.load"] }, OverlayView.Sample, OverlayView.SampleHistory, design);

    /// A small screen with a button in every corner.
    Border CornerPicker()
    {
        var g = new Grid { Width = 150, Height = 84 };
        var all = new List<(Button B, bool Right, bool Bottom)>();
        void Mark()
        {
            foreach (var (b, right, bottom) in all)
                b.SetResourceReference(BackgroundProperty, S.AnchorRight == right && S.AnchorBottom == bottom ? "AccentFillColorDefaultBrush" : "ControlFillColorDefaultBrush");
        }
        foreach (var (name, right, bottom) in new[] { (L("Top left", "Sol üst"), false, false), (L("Top right", "Sağ üst"), true, false), (L("Bottom left", "Sol alt"), false, true), (L("Bottom right", "Sağ alt"), true, true) })
        {
            var b = new Button
            {
                Width = 44, Height = 22, MinWidth = 0, MinHeight = 0, Padding = new(0), Margin = new(5), ToolTip = name,
                HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left, VerticalAlignment = bottom ? VerticalAlignment.Bottom : VerticalAlignment.Top,
            };
            AutomationProperties.SetName(b, name);
            b.Click += (_, _) => { (S.AnchorRight, S.AnchorBottom, S.OffsetX, S.OffsetY) = (right, bottom, 12, 12); Changed(); _app.Overlay.Place(); Mark(); };
            all.Add((b, right, bottom));
            g.Children.Add(b);
        }
        Mark();
        var screen = new Border { Child = g, CornerRadius = new(5), BorderThickness = new(2) };
        screen.SetResourceReference(Border.BorderBrushProperty, "ControlStrongStrokeColorDefaultBrush");
        return screen;
    }

    /// First start only: the three things worth choosing before anything else. Every choice shows on the real overlay at once.
    ScrollViewer Welcome(Action done)
    {
        var body = new StackPanel { Margin = new(40, 30, 40, 30), MaxWidth = 840 };
        var view = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        void Fill()
        {
            body.Children.Clear();
            void Ask(string q)
            {
                var t = Words(q, 16, bold: true);
                t.Margin = new(0, 24, 0, 10);
                body.Children.Add(t);
            }
            body.Children.Add(Words(L("Let's set up your overlay", "Overlay'ini ayarlayalım"), 30, bold: true));
            body.Children.Add(Words(L("It is already running in the corner of your screen and changes as you choose.", "Şu an ekranının köşesinde çalışıyor; sen seçtikçe o da değişiyor."), 14, dim: true));

            Ask(L("Language", "Dil"));
            var langs = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (code, name) in new[] { ("en", "English"), ("tr", "Türkçe") })
            {
                var b = new RadioButton { Content = name, IsChecked = S.Language == code, MinWidth = 110, Margin = new(0, 0, 8, 0), Style = (Style)_app.FindResource(typeof(System.Windows.Controls.Primitives.ToggleButton)) };
                b.Click += (_, _) => Dispatcher.BeginInvoke(() => { _app.SetLanguage(code); Fill(); });
                langs.Children.Add(b);
            }
            body.Children.Add(langs);

            Ask(L("Which one is you?", "Hangisi sana göre?"));
            int[] picks = [30, 9, 0, 10, 12, 26, 17, 24];
            var list = new ListBox { Background = Brushes.Transparent, BorderThickness = new(0), Padding = new(0), ItemContainerStyle = (Style)_app.FindResource("DesignItem") };
            list.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.PreviewMouseWheel += (_, e) => { e.Handled = true; view.ScrollToVerticalOffset(view.VerticalOffset - e.Delta); };
            foreach (int p in picks) list.Items.Add(new ListBoxItem { Content = Tile(p).Tile });
            list.SelectedIndex = Array.IndexOf(picks, S.Design);
            list.SelectionChanged += (_, _) => { if (list.SelectedIndex >= 0) { S.Design = picks[list.SelectedIndex]; _app.Changed(); } };
            body.Children.Add(list);
            body.Children.Add(Words(L($"There are {OverlayView.Designs.Length - picks.Length} more on the Overlay page.", $"Overlay sayfasında {OverlayView.Designs.Length - picks.Length} tane daha var."), 12, dim: true));

            Ask(L("Which corner?", "Hangi köşede dursun?"));
            var corner = CornerPicker();
            corner.HorizontalAlignment = HorizontalAlignment.Left;
            body.Children.Add(corner);

            var go = Button(L("Done", "Tamam"), done);
            go.SetResourceReference(StyleProperty, "AccentButtonStyle");
            (go.Margin, go.MinWidth, go.HorizontalAlignment) = (new(0, 28, 0, 0), 140, HorizontalAlignment.Left);
            body.Children.Add(go);
        }
        Fill();
        return view;
    }

    // ================= pages =================

    ScrollViewer Overview()
    {
        var (view, body) = Page(L("Overview", "Genel bakış"));
        var error = Words("", 14);
        error.Visibility = Visibility.Collapsed;
        body.Children.Add(error);
        var updates = new List<Action>();
        string Show(Metric m, float? v) { var (n, u) = Metrics.Format(m, v, S.Fahrenheit); return n + u; }

        // name on the left, number on the right, a thin line between rows
        void Lines(Panel p, IEnumerable<(string Name, Func<string> Value)> rows)
        {
            foreach (var (name, value) in rows)
            {
                var line = new DockPanel { Margin = new(0, 5, 0, 5) };
                var v = Words("–", 14, bold: true);
                DockPanel.SetDock(v, Dock.Right);
                line.Children.Add(v);
                line.Children.Add(Words(name, 13, dim: true));
                var border = new Border { Child = line, BorderThickness = new(0, 0, 0, 1) };
                border.SetResourceReference(Border.BorderBrushProperty, "DividerStrokeColorDefaultBrush");
                p.Children.Add(border);
                updates.Add(() => v.Text = value());
            }
        }

        var top = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new(0, 0, 0, 22) };
        foreach (var group in new[] { "cpu", "gpu" })
        {
            var items = Metrics.All.Where(m => m.Group == group).ToList();
            var half = new DockPanel { Margin = new(0, 0, 26, 12) };
            var dial = new DialView { Width = 176, Height = 176, Margin = new(0, 0, 22, 0), VerticalAlignment = VerticalAlignment.Top };
            half.Children.Add(dial);
            var list = new StackPanel();
            var device = Words("", 16, bold: true);
            (device.TextTrimming, device.TextWrapping, device.Margin) = (TextTrimming.CharacterEllipsis, TextWrapping.NoWrap, new(0, 2, 0, 6));
            list.Children.Add(device);
            Lines(list, items.Skip(1).Select(m => (m.Name, (Func<string>)(() => Show(m, _app.Last[m.Id])))).Append((L("Highest", "En yüksek"), () => Show(items[0], _app.Peaks.TryGetValue(items[0].Id, out var p) ? p : null))));
            half.Children.Add(list);
            top.Children.Add(half);
            updates.Add(() =>
            {
                string name = group == "cpu" ? _app.Last.CpuName : _app.Last.GpuName;
                device.Text = name.Length > 0 ? name : Metrics.GroupName(group);
                dial.Set(100 * (Metrics.Fraction(items[0], _app.Last) ?? 0), S.Limits[group][1], Show(items[0], _app.Last[items[0].Id]), Metrics.Short(group));
            });
        }
        body.Children.Add(top);

        Section(body, L("Last two minutes", "Son iki dakika"));
        var chart = new TempChart(_app) { Height = 150, Margin = new(0, 0, 0, 22) };
        body.Children.Add(chart);

        var bottom = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
        foreach (var group in new[] { "fps", "ram", "disk", "net" })
        {
            var column = new StackPanel { Margin = new(0, 0, 26, 16) };
            column.Children.Add(Words(Metrics.GroupName(group), 14, bold: true));
            Lines(column, Metrics.All.Where(m => m.Group == group).Select(m => (m.Name, (Func<string>)(() => Show(m, _app.Last[m.Id])))));
            bottom.Children.Add(column);
        }
        body.Children.Add(bottom);
        view.SizeChanged += (_, e) => (top.Columns, bottom.Columns) = (e.NewSize.Width < 760 ? 1 : 2, e.NewSize.Width < 760 ? 2 : 4);

        _onReading = () =>
        {
            error.Visibility = _app.Last.Error == null ? Visibility.Collapsed : Visibility.Visible;
            error.Text = L("Sensors could not be read: ", "Sensörler okunamadı: ") + _app.Last.Error;
            foreach (var u in updates) u();
            chart.InvalidateVisual();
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
        var hint = Words(L("Search", "Ara"), 14, dim: true);
        (hint.Margin, hint.VerticalAlignment, hint.IsHitTestVisible) = (new(11, 4, 0, 0), VerticalAlignment.Center, false);
        Grid.SetRow(hint, 1);
        g.Children.Add(hint);

        var rows = new ObservableCollection<SensorVm>();
        var shown = CollectionViewSource.GetDefaultView(rows);
        shown.GroupDescriptions.Add(new PropertyGroupDescription(nameof(SensorVm.Hardware)));
        shown.Filter = o => search.Text.Length == 0 || ((SensorVm)o).Key.Contains(search.Text, StringComparison.CurrentCultureIgnoreCase);
        search.TextChanged += (_, _) => { shown.Refresh(); hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };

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
        Choice(body, "\uE790", L("App color", "Uygulama rengi"), null, [L("Orange", "Turuncu"), L("Windows color", "Windows rengi")], () => S.WindowsAccent ? 1 : 0, v => { S.WindowsAccent = v == 1; _app.ApplyTheme(); });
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
        Switch(body, "\uE768", L("Opening animation", "Açılış animasyonu"), L("Click it to skip", "Tıklayınca atlanır"), () => S.Splash, v => S.Splash = v);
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

/// The instrument from the opening screen; the needle moves to each new value.
sealed class DialView : FrameworkElement
{
    static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(double), typeof(DialView), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    double _red = 90;
    string _text = "", _title = "";

    public void Set(double value, double red, string text, string title)
    {
        (_red, _text, _title) = (red, text, title);
        BeginAnimation(ValueProperty, new DoubleAnimation(value, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    protected override void OnRender(DrawingContext dc) =>
        OverlayView.Dial(dc, new(ActualWidth / 2, ActualHeight / 2), ActualWidth / 2 - 2, (double)GetValue(ValueProperty), _red, _text, "", _title, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}

/// CPU and GPU temperature on one scale, each line labelled where it ends.
sealed class TempChart(App app) : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        var dim = (Brush)FindResource("TextFillColorTertiaryBrush");
        var grid = new Pen((Brush)FindResource("DividerStrokeColorDefaultBrush"), 1);
        FormattedText T(string s, Brush b, bool bold = false) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new("Segoe UI" + (bold ? " Semibold" : "")), 11, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double left = 34, right = ActualWidth - 40, h = ActualHeight - 8;
        if (right <= left) return;
        double Y(double v) => 4 + h * (1 - Math.Clamp((v - 20) / 80, 0, 1));
        for (int v = 20; v <= 100; v += 20)
        {
            dc.DrawLine(grid, new(left, Y(v)), new(right, Y(v)));
            var t = T((app.Settings.Fahrenheit ? v * 9 / 5 + 32 : v) + "°", dim);
            dc.DrawText(t, new(left - 8 - t.Width, Y(v) - t.Height / 2));
        }
        double last = double.NaN;
        foreach (var (id, name, color) in new[] { ("cpu.temp", "CPU", Color.FromRgb(0x3E, 0x97, 0xD8)), ("gpu.temp", "GPU", Color.FromRgb(0x55, 0xAD, 0x5A)) })
        {
            var s = app.History[id];
            if (s.Count < 2) continue;
            double step = (right - left) / (History.Length - 1);
            var line = new StreamGeometry();
            using (var c = line.Open())
            {
                c.BeginFigure(new(right - (s.Count - 1) * step, Y(s[0])), false, false);
                for (int i = 1; i < s.Count; i++) c.LineTo(new(right - (s.Count - 1 - i) * step, Y(s[i])), true, true);
            }
            var b = new SolidColorBrush(color);
            dc.DrawGeometry(null, new Pen(b, 2) { LineJoin = PenLineJoin.Round }, line);
            double y = Y(s[^1]);
            if (Math.Abs(y - last) < 13) y = last + (y < last ? -13 : 13); // keep the two names apart
            last = y;
            var t = T(name, b, true);
            dc.DrawText(t, new(right + 8, y - t.Height / 2));
        }
    }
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
