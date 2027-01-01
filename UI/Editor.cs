using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using static ShowMyTemps.Lang;

namespace ShowMyTemps;

/// The Overlay page: the preview stays in view while everything about the overlay is changed underneath it.
sealed partial class MainWindow
{
    int _tab;
    bool _day;
    ContentControl _tabPage = new();

    record Palette(string En, string Tr, string Back, string Text, string Accent, Dictionary<string, string>? Parts = null);

    static readonly Palette[] Palettes =
    [
        new("Classic", "Klasik", "#000000", "#FF8B1F", "", new() { ["gpu"] = "#2BB673", ["cpu"] = "#2D9CE8", ["ram"] = "#2D9CE8", ["fps"] = "#E39A9A", ["disk"] = "#C7A5E8", ["net"] = "#E8D06A", ["sys"] = "#CFCFCF" }),
        new("Ice", "Buz", "#0D1822", "#E4F2FA", "#6CC4F0"),
        new("Amber", "Kehribar", "#130C04", "#FFC36B", "#FF9A2E"),
        new("Mint", "Nane", "#0C1613", "#E6F4ED", "#4FD19B"),
        new("Cherry", "Vişne", "#1B0D10", "#FBEAEA", "#F0484A"),
        new("Lilac", "Leylak", "#16121D", "#EFEAF8", "#A98BE8"),
        new("Concrete", "Beton", "#202224", "#F2F2F0", "#B9BDC1"),
        new("Cream", "Krem", "#F6F1E4", "#2A2620", "#C4532D"),
        new("White", "Beyaz", "#FFFFFF", "#1B1B1B", "#2472C8"),
    ];

    static readonly string[] Swatches =
        ("#FFFFFF #D6D6D6 #A3A3A3 #707070 #3D3D3D #1C1C1C #000000 #FF6B5E #E8432E #B3261B #FF8B1F #E06A00 #F2C14E #E0A800 #B8D65A #7BC043 #2BB673 #1B7F4F #4FD1C5 #1FA3A3 #6CC4F0 " +
         "#2D9CE8 #1D6FC2 #274690 #9B8CF0 #6F55D9 #C78BE8 #E87FB8 #C2477F #F4E3C1 #C9A66B #7A5230 #A8B59A #1D4F91 #14202E").Split(' ');

    FrameworkElement OverlayPage()
    {
        var page = new Grid { Margin = new(28, 20, 0, 0) };
        foreach (var h in new[] { GridLength.Auto, new GridLength(270), GridLength.Auto, new GridLength(1, GridUnitType.Star) }) page.RowDefinitions.Add(new() { Height = h });
        void Put(UIElement e, int row) { Grid.SetRow(e, row); page.Children.Add(e); }

        // ---- title and what applies to the whole design ----
        var head = new DockPanel { Margin = new(0, 0, 28, 14) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(actions, Dock.Right);
        var title = Words("", 28, bold: true);
        head.Children.Add(actions);
        head.Children.Add(title);
        Put(head, 0);

        // ---- preview: the overlay in its real corner, over something that looks like a game ----
        var preview = new OverlayView();
        var fit = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = preview, Margin = new(14) };
        var scene = new Scene { Day = _day };
        var stage = new Grid { Margin = new(0, 0, 28, 0) };
        stage.Children.Add(scene);
        stage.Children.Add(fit);
        stage.SizeChanged += (_, e) => stage.Clip = new RectangleGeometry(new(e.NewSize), 8, 8);
        Put(stage, 1);

        void Draw()
        {
            title.Text = OverlayView.Designs[S.Design].Name;
            (fit.HorizontalAlignment, fit.VerticalAlignment) = (S.AnchorRight ? HorizontalAlignment.Right : HorizontalAlignment.Left, S.AnchorBottom ? VerticalAlignment.Bottom : VerticalAlignment.Top);
            preview.LayoutTransform = new ScaleTransform(S.Scale / 100.0, S.Scale / 100.0);
            bool live = _app.Last.Values.Count > 0;
            // no game is in front while this window is, so FPS would always be missing from the preview
            var r = live ? new Reading { Values = new(_app.Last.Values), CpuName = _app.Last.CpuName, GpuName = _app.Last.GpuName, VramTotal = _app.Last.VramTotal, RamTotal = _app.Last.RamTotal } : OverlayView.Sample;
            if (live) foreach (var id in new[] { "fps", "fps.low", "frametime" }) r.Values.TryAdd(id, OverlayView.Sample[id]!.Value);
            preview.Show(S, r, live ? _app.History : OverlayView.SampleHistory, glide: S.Smooth);
        }

        void Action(string icon, string text, Action click)
        {
            var b = new Button { Content = Glyph(icon, 16), ToolTip = text, Width = 38, Height = 34, Padding = new(0), Margin = new(6, 0, 0, 0) };
            AutomationProperties.SetName(b, text);
            b.Click += (_, _) => click();
            actions.Children.Add(b);
        }
        Action("\uE793", L("Bright or dark scene", "Aydınlık ya da karanlık sahne"), () => { scene.Day = _day = !_day; scene.InvalidateVisual(); });
        Action("\uE8B1", L("Surprise me", "Rastgele seç"), () => { S.Design = (S.Design + Random.Shared.Next(1, OverlayView.Designs.Length)) % OverlayView.Designs.Length; Changed(); OpenTab(_tab); });
        Action("\uE7A7", L("Undo all changes to this design", "Bu tasarımdaki değişiklikleri geri al"), () => { S.Looks.Remove(S.Design); Changed(); OpenTab(_tab); });

        // ---- tabs ----
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 12, 0, 12) };
        string[] names = [L("Designs", "Tasarımlar"), L("Values", "Değerler"), L("Style", "Stil"), L("Position", "Konum")];
        for (int i = 0; i < names.Length; i++)
        {
            int at = i;
            var b = new RadioButton { Content = names[i], GroupName = "tabs", IsChecked = i == _tab, Style = (Style)_app.FindResource("Tab") };
            b.Checked += (_, _) => OpenTab(at);
            tabs.Children.Add(b);
        }
        Put(tabs, 2);
        _tabPage = new ContentControl { Focusable = false };
        Put(_tabPage, 3);

        _onChanged = Draw;
        _onReading = () => { Draw(); _onTabReading?.Invoke(); };
        _reopen = () => { OpenTab(_tab); Draw(); };
        Draw();
        OpenTab(_tab);
        return page;
    }

    Action? _onTabReading;

    public void OpenTab(int tab)
    {
        _tab = tab;
        _onTabReading = null;
        _app.Overlay.Movable = false;
        var body = new StackPanel { Margin = new(0, 0, 28, 24) };
        var view = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        switch (tab)
        {
            case 0: DesignsTab(body, view); break;
            case 1: ValuesTab(body); break;
            case 2: StyleTab(body); break;
            default: PositionTab(body); break;
        }
        _tabPage.Content = view;
        _onTabReading?.Invoke();
    }

    // ================= tabs =================

    void DesignsTab(Panel body, ScrollViewer view)
    {
        var list = new ListBox { Background = Brushes.Transparent, BorderThickness = new(0), Padding = new(0), ItemContainerStyle = (Style)_app.FindResource("DesignItem") };
        list.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        // the page scrolls, not the list
        list.PreviewMouseWheel += (_, e) => { e.Handled = true; view.ScrollToVerticalOffset(view.VerticalOffset - e.Delta); };
        var order = OverlayView.Order;
        foreach (int design in order) list.Items.Add(new ListBoxItem { Content = Tile(design).Tile });
        list.SelectedIndex = Array.IndexOf(order, S.Design);
        list.SelectionChanged += (_, _) => { if (list.SelectedIndex >= 0) { S.Design = order[list.SelectedIndex]; Changed(); } };

        var families = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 0, 10) };
        foreach (var (key, name) in OverlayView.Families)
        {
            var b = new RadioButton { Content = name, GroupName = "family", IsChecked = key == "", Style = (Style)_app.FindResource(typeof(ToggleButton)), Margin = new(0, 0, 6, 0) };
            b.Checked += (_, _) => { for (int i = 0; i < order.Length; i++) ((ListBoxItem)list.Items[i]).Visibility = key == "" || OverlayView.Designs[order[i]].Family == key ? Visibility.Visible : Visibility.Collapsed; };
            families.Children.Add(b);
        }
        body.Children.Add(families);
        body.Children.Add(list);
    }

    void ValuesTab(Panel body)
    {
        var intro = Words(L("Click a value to show or hide it. Drag parts and values to change their order; the first value is drawn largest.", "Göstermek ya da gizlemek için değere tıkla. Sırayı değiştirmek için sürükle; ilk değer en büyük çizilir."), 13, dim: true);
        intro.Margin = new(0, 0, 0, 10);
        body.Children.Add(intro);
        var live = new List<(Metric M, TextBlock T)>();
        var groups = new StackPanel();
        void Save()
        {
            S.Order = [.. groups.Children.Cast<FrameworkElement>().SelectMany(g => ((WrapPanel)((Grid)((Border)g).Child).Children[3]).Children.Cast<FrameworkElement>()).Select(c => (string)c.Tag)];
            Changed();
        }

        foreach (var g in S.Ordered())
        {
            var row = new Grid();
            foreach (var w in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) }) row.ColumnDefinitions.Add(new() { Width = w });
            void Put(FrameworkElement e, int column) { Grid.SetColumn(e, column); row.Children.Add(e); }

            var grip = new Border { Background = Brushes.Transparent, Cursor = Cursors.SizeNS, Padding = new(0, 8, 14, 8), Tag = "grip", Child = Glyph("\uE76F", 14), ToolTip = L("Drag to reorder", "Sıralamak için sürükle") };
            Put(grip, 0);
            string key = g.Key;
            Put(ColorButton(Metrics.GroupName(key), key), 1);

            string standard = Metrics.Short(key);
            var name = new TextBox { Text = S.Names.GetValueOrDefault(key, standard), Width = 120, MaxLength = 18, Margin = new(10, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = L("Name on the overlay", "Overlay'deki adı") };
            AutomationProperties.SetName(name, Metrics.GroupName(key));
            name.TextChanged += (_, _) =>
            {
                if (name.Text.Trim().Length == 0 || name.Text == standard) S.Names.Remove(key); else S.Names[key] = name.Text;
                Changed();
            };
            name.LostFocus += (_, _) => { if (name.Text.Trim().Length == 0) name.Text = standard; };
            Put(name, 2);

            var chips = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var m in g)
            {
                var text = new StackPanel { Orientation = Orientation.Horizontal };
                var value = new TextBlock { Margin = new(7, 0, 0, 0), Opacity = 0.65, MinWidth = 24 };
                text.Children.Add(new TextBlock { Text = m.Name });
                text.Children.Add(value);
                // the theme gives every text its own color; on a lit chip it has to follow the chip
                foreach (TextBlock t in text.Children) t.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground") { RelativeSource = new(RelativeSourceMode.FindAncestor, typeof(ToggleButton), 1) });
                live.Add((m, value));
                var chip = new ToggleButton { Content = text, Tag = m.Id, IsChecked = S.Items.Contains(m.Id), Margin = new(0, 3, 6, 3), Padding = new(11, 5, 11, 6) };
                AutomationProperties.SetName(chip, $"{Metrics.GroupName(key)} {m.Name}");
                chip.Click += (_, _) => { if (chip.IsChecked == true) S.Items.Add(m.Id); else S.Items.Remove(m.Id); Changed(); };
                chips.Children.Add(chip);
            }
            Reorderable(chips, gripOnly: false, Save);
            Put(chips, 3);
            var card = Card(row);
            card.Padding = new(14, 8, 14, 8);
            groups.Children.Add(card);
        }
        Reorderable(groups, gripOnly: true, Save);
        body.Children.Add(groups);

        var note = Words(_app.Hub.Fps.Error is { } err ? L("FPS cannot be measured: ", "FPS ölçülemiyor: ") + err
            : L("FPS works with DirectX 9–12 games. Vulkan and OpenGL games show none.", "FPS, DirectX 9–12 oyunlarında çalışır. Vulkan ve OpenGL oyunlarında görünmez."), 12, dim: true);
        note.Margin = new(1, 8, 0, 0);
        body.Children.Add(note);
        _onTabReading = () => { foreach (var (m, t) in live) { var (n, u) = Metrics.Format(m, _app.Last[m.Id], S.Fahrenheit); t.Text = n + u; } };
    }

    void StyleTab(Panel body)
    {
        var design = OverlayView.Designs[S.Design];
        var look = S.LookOf(S.Design);
        var themes = new WrapPanel { Margin = new(0, 0, 0, 2) };
        foreach (var p in Palettes)
        {
            Brush B(string c) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));
            var inside = new StackPanel { Orientation = Orientation.Horizontal };
            inside.Children.Add(new TextBlock { Text = "64°", Foreground = B(p.Text), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 10, 0) });
            foreach (var c in p.Parts?.Values.Distinct().Take(3) ?? [p.Accent])
                inside.Children.Add(new Border { Width = p.Parts == null ? 30 : 8, Height = 8, CornerRadius = new(4), Background = B(c), Margin = new(0, 2, 3, 0), VerticalAlignment = VerticalAlignment.Center });
            var tile = new StackPanel();
            tile.Children.Add(new Border { Background = B(p.Back), CornerRadius = new(5), Padding = new(12, 8, 12, 9), Width = 104, Child = inside });
            var name = Words(L(p.En, p.Tr), 12);
            (name.HorizontalAlignment, name.Margin) = (HorizontalAlignment.Center, new(0, 5, 0, 0));
            tile.Children.Add(name);
            var b = new Button { Content = tile, Padding = new(5), Margin = new(0, 0, 8, 8) };
            AutomationProperties.SetName(b, L(p.En, p.Tr));
            b.Click += (_, _) =>
            {
                (S.Look.Back, S.Look.Text, S.Look.Accent, S.Look.Parts) = (p.Back, p.Text, p.Accent, p.Parts == null ? [] : new(p.Parts));
                Changed();
                OpenTab(_tab);
            };
            themes.Children.Add(b);
        }
        body.Children.Add(themes);

        Section(body, L("Colors", "Renkler"));
        Row(body, null, L("Text and numbers", "Yazı ve sayılar"), null, ColorButton(L("Text and numbers", "Yazı ve sayılar"), "text"));
        Row(body, null, L("Bars and accents", "Çubuklar ve vurgular"), L("Parts can have their own color under Values", "Her parçanın kendi rengi Değerler bölümünde"), ColorButton(L("Bars and accents", "Çubuklar ve vurgular"), "accent"));
        Row(body, null, L("Background", "Arka plan"), null, ColorButton(L("Background", "Arka plan"), "back"));
        Range(body, null, L("Background opacity", "Arka plan opaklığı"), 0, 100, 5, "%", () => look.Opacity ?? design.Opacity, v => S.Look.Opacity = v);
        Switch(body, null, L("Color bars by value", "Çubukları değere göre renklendir"), L("Green when low, red when high", "Düşükken yeşil, yüksekken kırmızı"), () => look.HeatColors, v => S.Look.HeatColors = v);

        Section(body, L("Text and shape", "Yazı ve şekil"));
        string[] good = ["Cascadia Mono", "Consolas", "Bahnschrift", "Segoe UI", "Impact", "Georgia"];
        var installed = Fonts.SystemFontFamilies.Select(f => f.Source).Order().ToList();
        string own = L("The design's own", "Tasarımın kendisi");
        var fonts = new ComboBox { ItemsSource = new[] { own }.Concat(good.Where(installed.Contains)).Concat(installed.Except(good)).ToList(), Width = 220, MaxDropDownHeight = 360 };
        // every name in its own typeface; only the visible ones are created
        var item = new FrameworkElementFactory(typeof(TextBlock));
        item.SetBinding(TextBlock.TextProperty, new Binding());
        item.SetBinding(TextBlock.FontFamilyProperty, new Binding());
        item.SetValue(TextBlock.FontSizeProperty, 14.0);
        fonts.ItemTemplate = new DataTemplate { VisualTree = item };
        fonts.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        fonts.SelectedItem = look.Font.Length > 0 ? look.Font : own;
        fonts.SelectionChanged += (_, _) => { S.Look.Font = fonts.SelectedIndex <= 0 ? "" : (string)fonts.SelectedItem; Changed(); };
        Row(body, null, L("Font", "Yazı tipi"), null, fonts);
        Range(body, null, L("Size", "Boyut"), 60, 250, 5, "%", () => S.Scale, v => S.Scale = v);
        Range(body, null, L("Corner radius", "Köşe yuvarlaklığı"), 0, 24, 1, " px", () => look.Radius ?? (int)design.Radius, v => S.Look.Radius = v);
        Switch(body, null, L("Dark edge around text", "Yazının çevresinde koyu kenar"), L("Keeps it readable without a background", "Arka plan olmadan da okunur"), () => look.Outline ?? design.Outline, v => S.Look.Outline = v);
        Switch(body, null, L("Show model names", "Model adlarını göster"), L("RTX 5070 instead of GPU", "GPU yerine RTX 5070"), () => S.DeviceNames, v => S.DeviceNames = v);
        Switch(body, null, L("Let numbers and needles glide", "Sayılar ve ibreler kayarak değişsin"), L("Pauses by itself during fullscreen games", "Tam ekran oyunlarda kendiliğinden durur"), () => S.Smooth, v => S.Smooth = v);
    }

    void PositionTab(Panel body)
    {
        Row(body, null, L("Corner", "Köşe"), null, CornerPicker());
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length > 1)
            Choice(body, null, L("Monitor", "Ekran"), null, [.. screens.Select((x, i) => $"{i + 1} ({x.Bounds.Width} × {x.Bounds.Height})")],
                () => Math.Max(0, Array.FindIndex(screens, x => S.Monitor == "" ? x.Primary : x.DeviceName == S.Monitor)), v => { S.Monitor = screens[v].DeviceName; _app.Overlay.Place(); });
        var drag = new CheckBox { Style = (Style)_app.FindResource("Switch") };
        drag.Click += (_, _) => { _app.Overlay.Movable = drag.IsChecked == true; _app.Overlay.Refresh(); };
        Row(body, null, L("Drag it with the mouse", "Fareyle sürükle"), L("Turns off when you leave this tab", "Bu bölümden çıkınca kapanır"), drag);
        Switch(body, null, L("Only over fullscreen apps", "Sadece tam ekran uygulamalarda"), null, () => S.FullscreenOnly, v => S.FullscreenOnly = v);
    }

    // ================= controls =================

    /// Shows the color in use; a click opens the palette. part: "back", "text", "accent" or a group.
    Button ColorButton(string name, string part)
    {
        void Set(string hex)
        {
            var l = S.Look;
            if (part == "back") l.Back = hex;
            else if (part == "text") l.Text = hex;
            else if (part == "accent") l.Accent = hex;
            else if (hex.Length > 0) l.Parts[part] = hex;
            else l.Parts.Remove(part);
            Changed();
        }
        var chip = new Border { Width = 34, Height = 22, CornerRadius = new(4), BorderThickness = new(1) };
        chip.SetResourceReference(Border.BorderBrushProperty, "ControlStrongStrokeColorDefaultBrush");
        void Show() => chip.Background = new SolidColorBrush(OverlayView.ColorOf(S.LookOf(S.Design), OverlayView.Designs[S.Design], part));
        Show();
        var button = new Button { Content = chip, Padding = new(3), MinWidth = 0, ToolTip = L("Change color", "Rengi değiştir") };
        AutomationProperties.SetName(button, name);

        button.Click += (_, _) =>
        {
            var popup = new Popup { PlacementTarget = button, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4 };
            popup.Child = PaletteBox(((SolidColorBrush)chip.Background).Color, c => { Set(c); Show(); }, () => popup.IsOpen = false);
            popup.IsOpen = true;
        };
        return button;
    }

    /// Swatches, a hex box, the Windows color dialog and a way back to the original. set("") means original.
    public static Border PaletteBox(Color now, Action<string> set, Action close)
    {
        var box = new StackPanel { Width = 7 * 34 };
        var grid = new UniformGrid { Columns = 7 };
        var hex = new TextBox { Text = $"#{now.R:X2}{now.G:X2}{now.B:X2}", MaxLength = 7, Margin = new(2, 8, 2, 6) };
        AutomationProperties.SetName(hex, L("Color code", "Renk kodu"));
        foreach (var c in Swatches)
        {
            // plain boxes: a themed button would turn grey under the mouse, hiding the very color being picked
            var look = new ControlTemplate(typeof(Button));
            var fill = new FrameworkElementFactory(typeof(Border));
            fill.SetValue(Border.BackgroundProperty, new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)));
            fill.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            fill.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            fill.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(70, 128, 128, 128)));
            look.VisualTree = fill;
            var b = new Button { Template = look, Width = 30, Height = 26, Margin = new(2), ToolTip = c, Cursor = Cursors.Hand };
            AutomationProperties.SetName(b, c);
            b.Click += (_, _) => hex.Text = c;
            grid.Children.Add(b);
        }
        hex.TextChanged += (_, _) => { if (System.Text.RegularExpressions.Regex.IsMatch(hex.Text, "^#[0-9a-fA-F]{6}$")) set(hex.Text); };
        var more = new UniformGrid { Columns = 2 };
        void Half(string text, Action click)
        {
            var b = new Button { Content = text, Margin = new(2), HorizontalAlignment = HorizontalAlignment.Stretch };
            b.Click += (_, _) => { close(); click(); };
            more.Children.Add(b);
        }
        Half(L("More…", "Daha fazla…"), () =>
        {
            using var d = new System.Windows.Forms.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(now.R, now.G, now.B) };
            if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) set($"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}");
        });
        Half(L("Original", "Orijinal"), () => set(""));
        foreach (UIElement e in new UIElement[] { grid, hex, more }) box.Children.Add(e);
        var frame = new Border { Child = box, Padding = new(8), CornerRadius = new(8), BorderThickness = new(1) };
        frame.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorTertiaryBrush");
        frame.SetResourceReference(Border.BorderBrushProperty, "ControlStrokeColorDefaultBrush");
        return frame;
    }

    /// Where the dragged item belongs for this pointer position. Within a row or column the pointer has to pass the
    /// middle of a neighbour first, otherwise items of different size would swap back and forth.
    public static int DropIndex(List<Rect> boxes, int from, Point p)
    {
        int i = boxes.FindIndex(b => b.Contains(p));
        if (i < 0 || i == from) return from;
        bool beside = Math.Abs(boxes[i].Y - boxes[from].Y) < 1, below = Math.Abs(boxes[i].X - boxes[from].X) < 1;
        double past = beside ? p.X - boxes[i].X - boxes[i].Width / 2 : p.Y - boxes[i].Y - boxes[i].Height / 2;
        return !beside && !below || (i > from ? past > 0 : past < 0) ? i : from;
    }

    /// Lets the children of a panel be rearranged by dragging, or with Alt + arrow keys. gripOnly: only by the part tagged "grip".
    static void Reorderable(Panel panel, bool gripOnly, Action done)
    {
        FrameworkElement? item = null;
        Point start = default;
        bool dragging = false;

        FrameworkElement? ChildOf(object source, out bool grip)
        {
            grip = false;
            for (var d = source as DependencyObject; d != null; d = VisualTreeHelper.GetParent(d))
            {
                if (d is FrameworkElement { Tag: "grip" }) grip = true;
                if (d is FrameworkElement f && panel.Children.Contains(f)) return f;
            }
            return null;
        }
        void MoveTo(FrameworkElement e, int at) { panel.Children.Remove(e); panel.Children.Insert(at, e); }

        panel.PreviewMouseLeftButtonDown += (_, e) => { item = ChildOf(e.OriginalSource, out bool grip); if (gripOnly && !grip) item = null; start = e.GetPosition(panel); };
        panel.PreviewMouseMove += (_, e) =>
        {
            if (item == null || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(panel);
            if (!dragging)
            {
                if ((p - start).Length < 6) return; // still a click
                dragging = true;
                item.Opacity = 0.55;
                panel.CaptureMouse(); // the item itself leaves the tree for a moment whenever it moves
            }
            var boxes = panel.Children.Cast<FrameworkElement>().Select(c => new Rect(c.TranslatePoint(default, panel), c.RenderSize)).ToList();
            int from = panel.Children.IndexOf(item), to = DropIndex(boxes, from, p);
            if (to == from) return;
            MoveTo(item, to);
            panel.UpdateLayout();
        };
        void End()
        {
            if (!dragging) { item = null; return; }
            dragging = false;
            item!.Opacity = 1;
            item = null;
            panel.ReleaseMouseCapture();
            done();
        }
        panel.PreviewMouseLeftButtonUp += (_, e) => { e.Handled = dragging; End(); };
        panel.LostMouseCapture += (_, e) => { if (e.OriginalSource == panel) End(); };
        panel.PreviewKeyDown += (_, e) =>
        {
            int by = e.SystemKey is Key.Up or Key.Left ? -1 : e.SystemKey is Key.Down or Key.Right ? 1 : 0;
            if (by == 0 || e.Key != Key.System || ChildOf(e.OriginalSource, out bool grip) is not { } child) return;
            int to = panel.Children.IndexOf(child) + by;
            if (to < 0 || to >= panel.Children.Count) return;
            e.Handled = true;
            MoveTo(child, to);
            ((UIElement)e.OriginalSource).Focus();
            done();
        };
    }
}

/// A landscape to judge the overlay against, so it is seen over a picture and not over flat grey.
sealed class Scene : FrameworkElement
{
    public bool Day;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        var c = Day ? ("#6FB2DC", "#F6DDB0", "#FFF6DC", new[] { "#9DB7C4", "#6F958F", "#3F6B55", "#254436" })
                    : ("#0B1526", "#2C5364", "#E9E4CF", new[] { "#1F3A48", "#152A35", "#0D1C24", "#071015" });
        dc.DrawRectangle(new LinearGradientBrush(C(c.Item1), C(c.Item2), 90), null, new(0, 0, w, h));
        dc.DrawEllipse(new SolidColorBrush(C(c.Item3)), null, new(w * 0.68, h * 0.3), h * 0.085, h * 0.085);
        var rnd = new Random(4);
        if (!Day) for (int i = 0; i < 70; i++) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)rnd.Next(40, 190), 255, 255, 255)), null, new(rnd.NextDouble() * w, rnd.NextDouble() * h * 0.5, 1.3, 1.3));
        for (int layer = 0; layer < 4; layer++)
        {
            double y = h * (0.52 + layer * 0.12), x = -20;
            var ridge = new StreamGeometry();
            using (var g = ridge.Open())
            {
                g.BeginFigure(new(-20, h), true, true);
                while (x < w + 60)
                {
                    g.LineTo(new(x, y - (layer < 2 ? rnd.NextDouble() * h * (0.3 - layer * 0.1) : rnd.NextDouble() * 9)), false, true);
                    x += layer < 2 ? 46 + rnd.NextDouble() * 60 : 22;
                }
                g.LineTo(new(x, h), false, true);
            }
            var paint = new SolidColorBrush(C(c.Item4[layer]));
            dc.DrawGeometry(paint, null, ridge);
            if (layer < 2) continue;
            // pines
            for (x = rnd.Next(20); x < w; x += rnd.Next(layer == 2 ? 14 : 26, layer == 2 ? 44 : 110))
            {
                double tall = h * (layer == 2 ? 0.1 : 0.22) * (0.7 + rnd.NextDouble() * 0.6), half = tall * 0.22;
                var tree = new StreamGeometry();
                using (var g = tree.Open())
                {
                    g.BeginFigure(new(x, y - tall), true, true);
                    for (int k = 1; k <= 4; k++) { double ky = y - tall + tall * k / 4; g.LineTo(new(x + half * k / 4 + 2, ky), false, true); g.LineTo(new(x + half * k / 8, ky - 1), false, true); }
                    g.LineTo(new(x, y + 8), false, true);
                    for (int k = 4; k >= 1; k--) { double ky = y - tall + tall * k / 4; g.LineTo(new(x - half * k / 8, ky - 1), false, true); g.LineTo(new(x - half * k / 4 - 2, ky), false, true); }
                }
                dc.DrawGeometry(paint, null, tree);
            }
        }
    }
}
