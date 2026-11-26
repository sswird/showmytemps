namespace ShowMyTemps.UI;

internal sealed class MainWindow : Form
{
    private const int OverlayTab = 0, DataTab = 1, PerfTab = 2, SettingsTab = 3;
    private static readonly string[] TabNames = ["Overlay", "Veriler", "Performans", "Ayarlar"];

    private readonly App _app;
    private readonly TabBar _tabs;
    private readonly Panel _host;
    private readonly PreviewPanel _preview;
    private readonly Page?[] _pages = new Page?[TabNames.Length];
    private readonly List<Action> _syncs = [];
    private readonly Dictionary<string, Font> _fontCache = [];
    private readonly Dictionary<string, Bitmap> _swatches = [];
    private Dashboard? _dash;
    private SensorList? _sensorList;
    private bool _showSensors;
    private PageTransition? _fx;
    private Tween? _fade;
    private int _current = -1;

    private Settings St => _app.St;
    private int S(float v) => Ui.S(this, v);

    public MainWindow(App app)
    {
        _app = app;

        Text = "ShowMyTemps";
        Icon = AppIcon.Load(32);
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Ui.Bg;
        ForeColor = Ui.Text;
        Font = Ui.Font(9f);
        PlaceWindow();
        if (Motion.Enabled) Opacity = 0; // OnShown'da yumuşakça belirir

        _host = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Bg };
        _preview = new PreviewPanel(app) { Dock = DockStyle.Right, Width = S(280) };
        _tabs = new TabBar(TabNames) { Dock = DockStyle.Top };

        // dock sırası: önce dolgu, sonra sağ, en son üst (sekmeler tüm genişliği kaplasın)
        Controls.Add(_host);
        Controls.Add(_preview);
        Controls.Add(_tabs);

        _tabs.Picked += ShowTab;
        ShowTab(OverlayTab);
        UpdateReadouts();

        _app.SettingsChanged += Sync;
        _app.SnapshotArrived += OnData;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.TitleBar(Handle, Ui.Side, Ui.Text, !Ui.IsLight);
        Chrome.Init(this);
    }

    // Windows'un başlık çubuğu yok; üst şerit (sekmeler) onun yerine geçer
    protected override void WndProc(ref Message m)
    {
        if (Chrome.Handle(this, ref m, base.WndProc, _tabs?.Height ?? 0, resizable: true)) return;
        base.WndProc(ref m);
    }

    public int CurrentPage => Math.Max(0, Array.FindIndex(_pages, p => p is { Visible: true }));

    public void GoToPage(int i)
    {
        if (i <= 0 || i >= _pages.Length) return;
        _tabs.SelectedIndex = i;
        ShowTab(i);
    }

    /// Sayfalar ilk açıldıklarında kurulur; pencere bu yüzden hızlı açılır.
    private void ShowTab(int i)
    {
        bool animate = Motion.Enabled && _current >= 0 && _current != i && IsHandleCreated && Visible &&
                       WindowState != FormWindowState.Minimized;
        Shot? from = null;
        if (animate && _pages[_current] is { IsHandleCreated: true } cur)
            try { from = new Shot(cur); } catch { from = null; }
        int dir = Math.Sign(i - Math.Max(0, _current));
        _current = i;

        if (_pages[i] == null)
        {
            int first = _syncs.Count;
            var p = i switch
            {
                DataTab => BuildData(),
                PerfTab => BuildPerformance(),
                SettingsTab => BuildSettings(),
                _ => BuildOverlay(),
            };
            // durumlar ve boyut pencereler oluşmadan verilir: sonradan her değişiklik bir Windows çağrısı olurdu
            if (_host.ClientSize.Width > 0) p.Size = _host.ClientSize;
            p.Suspend();
            for (int k = first; k < _syncs.Count; k++) _syncs[k]();
            p.Resume();
            p.Dock = DockStyle.Fill;
            _pages[i] = p;
            _host.Controls.Add(p);
        }
        for (int j = 0; j < _pages.Length; j++)
            if (_pages[j] is Page p) p.Visible = j == i;
        UpdatePreviewVisibility();
        _app.Hub.WantAll = i == PerfTab && _showSensors;
        _app.Hub.Poke();
        Sync();
        if (i == PerfTab)
        {
            _dash?.Reset(_app.Last);
            _dash?.Refresh(layoutMayChange: true);
        }

        if (animate && _pages[i] is { IsHandleCreated: true } page)
        {
            Shot to;
            try { to = new Shot(page); }
            catch { from?.Dispose(); return; }
            if (_fx == null)
            {
                _fx = new PageTransition();
                _host.Controls.Add(_fx);
            }
            _fx.Play(from, to, dir);
        }
        else from?.Dispose();
    }

    private void UpdatePreviewVisibility()
    {
        bool want = St.ShowPreview && _current is OverlayTab or DataTab;
        if (_preview.Visible != want) _preview.Visible = want;
    }

    private void OnData()
    {
        UpdateReadouts();
        if (_pages[PerfTab] is not { Visible: true } || WindowState == FormWindowState.Minimized) return;
        if (_showSensors) _sensorList?.Update(_app.Last.All);
        else
        {
            _dash?.Push(_app.Last);
            _dash?.Refresh(layoutMayChange: true);
        }
    }

    /// Üst şeritteki canlı değerler: işlemci, ekran kartı ve (oyun açıksa) FPS.
    private void UpdateReadouts()
    {
        var s = _app.Last;
        if (!s.Ready || !St.ShowReadouts) { _tabs.SetReadouts([]); return; }
        string T(float? c) => c is float v ? (St.Fahrenheit ? v * 9f / 5f + 32f : v).ToString("0", Ui.Tr) + "°" : "–";
        Color C(float? c, int warn, int hot) => c is not float v ? Ui.Faint : v >= hot ? Ui.Hot : v >= warn ? Ui.Warm : Ui.Text;
        var list = new List<(string, string, Color)>(3) { ("CPU", T(s.CpuTemp), C(s.CpuTemp, St.CpuWarn, St.CpuHot)) };
        if (s.GpuName.Length > 0) list.Add(("GPU", T(s.GpuTemp), C(s.GpuTemp, St.GpuWarn, St.GpuHot)));
        if (s.Fps is float f) list.Add(("FPS", f.ToString("0", Ui.Tr), Ui.Text));
        _tabs.SetReadouts([.. list]);
    }

    private void Sync()
    {
        // tüm sayfalar: yerleşim eşitleme bitince bir kez yapılır
        foreach (var p in _pages) p?.Suspend();
        try { foreach (var s in _syncs) s(); }
        finally { foreach (var p in _pages) p?.Resume(); }
        UpdateReadouts();
        UpdatePreviewVisibility();
        if (TopMost != St.MainTopMost) TopMost = St.MainTopMost;
    }

    // ================= pencere boyutu =================

    private void PlaceWindow()
    {
        var work = Screen.FromPoint(Cursor.Position).WorkingArea;
        MinimumSize = new Size(Math.Min(S(720), work.Width - S(20)), Math.Min(S(480), work.Height - S(20)));
        StartPosition = FormStartPosition.Manual;

        var saved = new Rectangle(St.WinX, St.WinY, St.WinW, St.WinH);
        bool savedOk = St.WinRev >= 4 && St.WinW > 0 && St.WinH > 0 &&
                       Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(
                           new Rectangle(saved.X + 40, saved.Y + 10, Math.Max(1, saved.Width - 80), 40)));
        if (savedOk)
        {
            Bounds = saved;
            if (St.WinMax) WindowState = FormWindowState.Maximized;
            return;
        }

        int w = Math.Min(work.Width, Math.Max(MinimumSize.Width, Math.Min(S(1100), (int)(work.Width * 0.8))));
        int h = Math.Min(work.Height, Math.Max(MinimumSize.Height, Math.Min(S(720), (int)(work.Height * 0.86))));
        Bounds = new Rectangle(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 2, w, h);
    }

    private void SavePlacement()
    {
        St.WinMax = WindowState == FormWindowState.Maximized;
        St.WinRev = 4;
        var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        if (r.Width > 0 && r.Height > 0)
        {
            St.WinX = r.X; St.WinY = r.Y; St.WinW = r.Width; St.WinH = r.Height;
        }
        _app.QueueSave();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        BringToFrontHard();
        if (Opacity < 1)
        {
            // açılış: pencere yumuşakça belirir
            _fade = new Tween(0, () => { if (!IsDisposed && _fade != null) Opacity = Math.Min(1.0, _fade.Value); }, Motion.Standard);
            // tam opak olunca katmanlı pencere modu kalkar; içerik o an hemen yeniden çizilsin (siyah kare olmasın)
            _fade.To(1, 220, () => { if (!IsDisposed) Refresh(); });
        }
    }

    /// UAC'tan sonra açılan pencere bazen arkada kalıyor; bir anlığına en üste alıp öne çekiyoruz.
    public void BringToFrontHard()
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        TopMost = true;
        Activate();
        BringToFront();
        TopMost = St.MainTopMost;
        Activate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        _tabs?.Invalidate();
        if (_preview == null) return;
        // simge durumundayken overlay yine kilitli davransın
        if (IsHandleCreated && Visible) _app.SetMoveMode(WindowState != FormWindowState.Minimized);
        if (WindowState == FormWindowState.Minimized) return;
        int pw = Math.Clamp((int)(ClientSize.Width * 0.3), S(290), S(360));
        if (_preview.Width != pw) _preview.Width = pw;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SavePlacement();
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _app.SettingsChanged -= Sync;
        _app.SnapshotArrived -= OnData;
        _app.Hub.WantAll = false;
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var f in _fontCache.Values) f.Dispose();
            foreach (var b in _swatches.Values) b.Dispose();
        }
        base.Dispose(disposing);
    }

    // ================= satır yardımcıları =================

    private Row ToggleRow(string title, Func<bool> get, Action<bool> set, bool hub = false)
    {
        var t = new Toggle();
        t.CheckedChanged += (_, _) => { set(t.Checked); _app.Changed(hub); };
        _syncs.Add(() => t.Checked = get());
        return new Row(title, null, t);
    }

    private Row SegRow(string title, string[] items, Func<int> get, Action<int> set, bool hub = false)
    {
        var s = new Segmented(items);
        s.Picked += i => { set(i); _app.Changed(hub); };
        _syncs.Add(() => s.SelectedIndex = get());
        return new Row(title, null, s);
    }

    private Row SliderRow(string title, int min, int max, int step, Func<int> get, Action<int> set, Func<int, string> fmt)
    {
        var s = new Slider { Min = min, Max = max, Step = step, Format = fmt };
        s.ValueChanged += v => { set(v); _app.Changed(); };
        _syncs.Add(() => s.Value = get());
        return new Row(title, null, s);
    }

    private Row ColorRow(string title, Swatches sw, Func<string> get, Action<string> set, Func<Color>? themeColor = null)
    {
        sw.Picked += v => { set(v); _app.Changed(); };
        _syncs.Add(() =>
        {
            if (themeColor != null) sw.ThemeColor = themeColor();
            sw.Value = get();
        });
        return new Row(title, null, sw);
    }

    private static Row ButtonRow(string title, string? desc, string button, Action onClick, bool danger = false)
    {
        var b = new UiButton(button) { Danger = danger };
        b.Click += (_, _) => onClick();
        return new Row(title, desc, b);
    }

    /// İlk tıkta "Emin misin?" der, 3 saniye içinde ikinci tıkta yapar.
    private static Row ConfirmRow(string title, string? desc, string button, Action onConfirm)
    {
        var b = new UiButton(button);
        var timer = new System.Windows.Forms.Timer { Interval = 3000 };
        bool armed = false;
        void Disarm() { armed = false; b.Text = button; b.Danger = false; b.Invalidate(); }
        timer.Tick += (_, _) => { timer.Stop(); Disarm(); };
        b.Click += (_, _) =>
        {
            if (!armed)
            {
                armed = true;
                b.Text = "Emin misin?";
                b.Danger = true;
                timer.Start();
                return;
            }
            timer.Stop();
            Disarm();
            onConfirm();
        };
        b.Disposed += (_, _) => timer.Dispose();
        return new Row(title, desc, b);
    }

    /// Katlanır bölüm: başlığa tıklayınca altındaki kart kayarak açılır/kapanır, durum hatırlanır.
    private void Fold(Page p, string title, string id, string icon, Action build)
    {
        bool open = St.OpenSections.Contains(id);
        var header = new FoldHeader(title, open, icon);
        p.Add(header);
        build();
        var card = p.LastCard!;
        p.SetCollapsed(card, !open);
        header.Toggled += o =>
        {
            if (o) { if (!St.OpenSections.Contains(id)) St.OpenSections.Add(id); }
            else St.OpenSections.Remove(id);
            _app.QueueSave();
            p.SetCollapsed(card, !o, animate: true);
        };
    }

    // ================= Overlay =================

    private Page BuildOverlay()
    {
        // galeri geniş pencerede daha çok sütuna yayılabilsin
        var p = new Page { AllowColumns = true, MaxWidth = 960 };
        p.BeginBatch();
        {
            var t = new Toggle();
            t.CheckedChanged += (_, _) => { if (t.Checked != _app.Overlay.IsShown) _app.ToggleOverlay(); };
            _syncs.Add(() => t.Checked = _app.Overlay.IsShown);
            p.Add(new Row("Overlay'i göster", null, t));
        }
        p.Add(SegRow("Görünürlük", ["Her zaman", "Sadece tam ekranda"], () => St.Visibility, i => St.Visibility = i));
        p.Wide(p.LastCard!);

        // ---- hazır tasarımlar (başlığı ve "tümünü göster" kendi içinde) ----
        var presets = new PresetGrid(_app);
        presets.Picked += pr => _app.ApplyPreset(pr);
        _syncs.Add(presets.SyncSelection);
        p.Add(presets);
        p.Wide(presets);

        // ---- düzen ----
        p.Add(new SectionHeader("DÜZEN"));
        {
            var drop = new DropButton();
            foreach (int i in Layouts.MenuOrder) drop.Items.Add((Layouts.All[i].Name, i));
            drop.Picked += v => { if (v is int i) _app.SetLayout(i); };
            _syncs.Add(() => drop.Selected = St.Layout);
            p.Add(new Row("Düzen", null, drop));
        }
        var arrange = SegRow("Dizilim", Layouts.Arrangements, () => St.Arrange, i => St.Arrange = i);
        p.Add(arrange);
        var cols = SegRow("Sütun", ["2", "3", "4"], () => St.GridCols - 2, i => St.GridCols = i + 2);
        p.Add(cols);
        arrange.Collapsed = St.Layout != Layouts.Custom;
        cols.Collapsed = St.Layout != Layouts.Custom || St.Arrange != 3;
        _syncs.Add(() =>
        {
            bool a = St.Layout != Layouts.Custom, c = St.Layout != Layouts.Custom || St.Arrange != 3;
            if (arrange.Collapsed == a && cols.Collapsed == c) return;
            // satırlar belirip kaybolurken sayfa zıplamasın
            p.Morph(() => { arrange.Collapsed = a; cols.Collapsed = c; });
        });
        {
            var drop = new DropButton { ItemImage = v => v is string id ? Swatch(id) : null };
            foreach (var t in Theme.All) drop.Items.Add((t.Name, t.Id));
            drop.Picked += v => { if (v is string id) _app.ApplyTheme(Theme.Get(id)); };
            _syncs.Add(() => drop.Selected = St.Theme);
            p.Add(new Row("Tema", null, drop));
        }
        p.Add(SegRow("Panel", ["Düz", "Cam", "Çerçeve"], () => St.PanelStyle, i => St.PanelStyle = i));
        p.Add(SliderRow("Boyut", 75, 200, 5, () => St.Scale, v => St.Scale = v, Lang.Pct));
        p.Add(SliderRow("Arka plan", 0, 100, 1, () => St.Background, v => St.Background = v, Lang.Pct));
        p.Add(SliderRow("Saydamlık", 20, 100, 5, () => St.Opacity, v => St.Opacity = v, Lang.Pct));

        // ---- katlanır bölümler ----
        Fold(p, "RENKLER", "colors", "palette", () =>
        {
            p.Add(ColorRow("Çubuk ve grafik", new Swatches(heat: true), () => St.Accent, v => St.Accent = v,
                () => Color.FromArgb(255, Theme.Get(St.Theme).Bar)));
            p.Add(ColorRow("Etiketler", new Swatches(groups: true, palette: Swatches.LightColors), () => St.LabelColor,
                v => St.LabelColor = v, () => Theme.Get(St.Theme).Dim));
            p.Add(ColorRow("Değerler", new Swatches(heat: true, palette: Swatches.LightColors), () => St.ValueColor,
                v => St.ValueColor = v, () => Theme.Get(St.Theme).Fg));
            p.Add(ColorRow("Arka plan", new Swatches(palette: Swatches.DarkColors), () => St.BgColor,
                v => St.BgColor = v, () => Theme.Get(St.Theme).Bg));
            p.Add(ColorRow("Kenarlık", new Swatches(palette: Swatches.LightColors), () => St.BorderColor,
                v => St.BorderColor = v, () => Color.FromArgb(255, Theme.Get(St.Theme).Fg)));
        });

        Fold(p, "YAZI", "text", "type", () =>
        {
            var drop = new DropButton { ItemFont = v => v is string s && s.Length > 0 ? CachedFont(s) : null };
            drop.Items.Add(("Varsayılan", ""));
            foreach (var f in Fonts.Available()) drop.Items.Add((f, f));
            drop.Picked += v => { St.Font = v as string ?? ""; _app.Changed(); };
            _syncs.Add(() =>
            {
                drop.Items[0] = ($"{Lang.L("Varsayılan")} ({Theme.Get(St.Theme).Font})", "");
                drop.Selected = Fonts.Exists(St.Font) ? St.Font : "";
            });
            p.Add(new Row("Yazı tipi", null, drop));
            p.Add(SegRow("Değer kalınlığı", ["Normal", "Kalın", "İnce"], () => St.ValueWeight, i => St.ValueWeight = i));
            p.Add(SliderRow("Değer boyutu", 70, 150, 5, () => St.ValueSize, v => St.ValueSize = v, Lang.Pct));
            p.Add(SliderRow("Etiket boyutu", 70, 150, 5, () => St.LabelSize, v => St.LabelSize = v, Lang.Pct));
            p.Add(SegRow("Etiketler", ["Yazı", "İkon"], () => St.LabelStyle, i => St.LabelStyle = i));
            p.Add(SegRow("Yazı efekti", ["Yok", "Gölge", "Kontur"], () => St.TextFx, i => St.TextFx = i));
            p.Add(SegRow("Derece", ["°C", "°"], () => St.TempSymbol, i => St.TempSymbol = i));
            p.Add(SegRow("Ondalık", ["4,85", "4.85"], () => St.DecimalDot ? 1 : 0, i => St.DecimalDot = i == 1));
            {
                var tf = new TextField(Lang.L("Başlık yok"), 24);
                tf.Changed += v => { St.OverlayTitle = v; _app.Changed(); };
                _syncs.Add(() => tf.Value = St.OverlayTitle);
                p.Add(new Row("Başlık", null, tf));
            }
            p.Add(SegRow("Yüzde", ["%38", "38%"], () => St.PercentAfter ? 1 : 0, i => St.PercentAfter = i == 1));
        });

        Fold(p, "YERLEŞİM", "layout", "layout-grid", () =>
        {
            p.Add(SegRow("Satır aralığı", ["Dar", "Normal", "Geniş"], () => St.Density, i => St.Density = i));
            p.Add(SliderRow("İç boşluk", 50, 200, 10, () => St.Padding, v => St.Padding = v, Lang.Pct));
            p.Add(SliderRow("Köşeler", 0, 16, 1, () => St.Radius, v => St.Radius = v, v => $"{v} px"));
            p.Add(SegRow("Kenarlık", ["Yok", "İnce", "Kalın"], () => St.Border ? St.BorderWidth : 0, i =>
            {
                St.Border = i > 0;
                if (i > 0) St.BorderWidth = i;
            }));
            p.Add(SegRow("Çubuk kalınlığı", ["Yok", "İnce", "Kalın"], () => St.BarStyle, i => St.BarStyle = i));
            p.Add(SegRow("Çubuk biçimi", ["Kapsül", "Düz", "Bölmeli"], () => St.BarShape, i => St.BarShape = i));
            p.Add(ToggleRow("Ayırıcı çizgiler", () => St.Separators, v => St.Separators = v));
            int[] lens = [30, 60, 90];
            p.Add(SegRow("Grafik uzunluğu", ["Kısa", "Orta", "Uzun"], () => Math.Max(0, Array.IndexOf(lens, St.GraphLen)),
                i => St.GraphLen = lens[i]));
        });

        Fold(p, "EFEKTLER", "effects", "zap", () =>
        {
            p.Add(ToggleRow("Değer animasyonu", () => St.OverlayAnim, v => St.OverlayAnim = v));
            p.Add(ToggleRow("Kritik sıcaklıkta parla", () => St.HotPulse, v => St.HotPulse = v));
            p.Add(ToggleRow("Panel gölgesi", () => St.PanelShadow, v => St.PanelShadow = v));
            p.Add(SliderRow("Gölge yoğunluğu", 20, 200, 10, () => St.ShadowStrength, v => St.ShadowStrength = v, Lang.Pct));
            p.Add(ToggleRow("Renk şeridi", () => St.AccentStrip, v => St.AccentStrip = v));
            p.Add(ToggleRow("Fare üstündeyken soluklaş", () => St.HoverFade, v => St.HoverFade = v));
            p.Add(ToggleRow("Oyundayken animasyonları kapat", () => St.GameCalm, v => St.GameCalm = v));
        });

        Fold(p, "KONUM", "position", "move", () =>
        {
            Screen? targetScreen = null;
            var corners = new Segmented("Sol üst", "Sağ üst", "Sol alt", "Sağ alt") { ActionMode = true };
            corners.Picked += i => _app.Overlay.MoveToCorner(i, targetScreen);
            p.Add(new Row("Köşeye taşı", "Bu pencere açıkken overlay'i sürükleyerek de taşıyabilirsin", corners, stacked: true, stretch: true));
            var screens = Screen.AllScreens;
            if (screens.Length > 1)
            {
                var drop = new DropButton();
                for (int i = 0; i < screens.Length; i++)
                    drop.Items.Add(($"{Lang.L("Ekran")} {i + 1} ({screens[i].Bounds.Width}x{screens[i].Bounds.Height})" +
                                    (screens[i].Primary ? Lang.L(", ana ekran") : ""), i));
                drop.Picked += v =>
                {
                    if (v is int i && i < screens.Length)
                    {
                        targetScreen = screens[i];
                        _app.Overlay.MoveToCorner(0, targetScreen);
                    }
                };
                _syncs.Add(() => drop.Selected = targetScreen != null ? Array.IndexOf(screens, targetScreen) : _app.Overlay.ScreenIndex);
                p.Add(new Row("Ekran", null, drop));
            }
            p.Add(SliderRow("Kenar boşluğu", 0, 48, 2, () => St.EdgeMargin, v => St.EdgeMargin = v, v => $"{v} px"));
        });

        Fold(p, "ETİKET ADLARI", "labels", "tag", () =>
        {
            foreach (var key in new[] { "CPU", "GPU", "RAM", "DISK", "NET", "FPS", "VRAM" })
            {
                var tf = new TextField(key);
                tf.Changed += v =>
                {
                    // yazarken kırpma yok (boşluk yazılabilsin); çizerken kırpılır
                    if (string.IsNullOrWhiteSpace(v) || v.Trim() == key) St.Labels.Remove(key);
                    else St.Labels[key] = v;
                    _app.Changed();
                };
                _syncs.Add(() => tf.Value = St.Labels.GetValueOrDefault(key, ""));
                p.Add(new Row(key, null, tf));
            }
            p.Add(ButtonRow("Varsayılan adlar", null, "Sıfırla", () => { St.Labels.Clear(); _app.Changed(); }));
        });
        p.EndBatch();
        return p;
    }

    /// Tema menüsündeki küçük renk örneği: temanın zemini, yazısı ve çubuk rengi.
    private Bitmap Swatch(string themeId)
    {
        if (_swatches.TryGetValue(themeId, out var b)) return b;
        var t = Theme.Get(themeId);
        int sz = S(16);
        b = new Bitmap(sz, sz);
        using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using (var p = Ui.Round(new RectangleF(0.5f, 0.5f, sz - 1.5f, sz - 1.5f), S(3)))
            {
                using var bg = new SolidBrush(t.SuggestedBackground < 50 ? Color.FromArgb(90, 100, 112) : Color.FromArgb(255, t.Bg));
                g.FillPath(bg, p);
                using var pen = new Pen(Color.FromArgb(70, 255, 255, 255));
                g.DrawPath(pen, p);
            }
            using (var fg = new SolidBrush(t.Fg)) g.FillRectangle(fg, S(3), S(4), S(7), S(2));
            using (var bar = new SolidBrush(Color.FromArgb(255, t.Bar))) g.FillRectangle(bar, S(3), S(10), S(10), S(2));
        }
        _swatches[themeId] = b;
        return b;
    }

    private Font CachedFont(string family)
    {
        if (!_fontCache.TryGetValue(family, out var f))
        {
            f = Fonts.Create(family, 9f * Ui.Scale, FontStyle.Regular, GraphicsUnit.Point);
            _fontCache[family] = f;
        }
        return f;
    }

    // ================= Veriler =================

    private static readonly (string Id, string Title)[] DataGroups =
    [
        ("fps", "FPS"), ("cpu", "İŞLEMCİ"), ("gpu", "EKRAN KARTI"), ("ram", "BELLEK"),
        ("disk", "DİSKLER"), ("net", "AĞ"), ("sys", "DİĞER"),
    ];

    /// Grubun içinde kısa ad yeter: "İşlemci sıcaklığı" yerine İŞLEMCİ altında "Sıcaklık".
    private static string ShortName(string id) => id switch
    {
        "fps" => "FPS",
        "frametime" => "Kare süresi",
        "fps.low" => "1% düşük FPS",
        "cpu.temp" or "gpu.temp" or "disk.temp" => "Sıcaklık",
        "gpu.hotspot" => "Sıcak nokta",
        "cpu.load" or "gpu.load" or "ram.load" => "Kullanım",
        "cpu.clock" or "gpu.clock" => "Saat hızı",
        "cpu.power" or "gpu.power" => "Güç",
        "gpu.vram" => "VRAM",
        "gpu.fan" => "Fan",
        "ram.used" => "Kullanılan",
        "disk.read" => "Okuma hızı",
        "disk.write" => "Yazma hızı",
        "net.down" => "İndirme",
        "net.up" => "Yükleme",
        "sys.time" => "Saat",
        _ => Metrics.Get(id)?.Name ?? id,
    };

    private static string GroupOf(OverlayItem it) => Metrics.Get(it.Id)?.Group ?? "";

    /// Grupların overlay'deki sırası: listede ilk göründükleri sıra.
    private List<string> GroupOrder()
    {
        var order = new List<string>();
        foreach (var it in St.Items)
        {
            string g = GroupOf(it);
            if (!order.Contains(g)) order.Add(g);
        }
        return order;
    }

    private List<OverlayItem> ItemsOf(string group) => St.Items.Where(it => GroupOf(it) == group).ToList();

    private OverlayItem? ItemAt(string group, int pos)
    {
        var list = ItemsOf(group);
        return pos >= 0 && pos < list.Count ? list[pos] : null;
    }

    /// Listeyi verilen grup sırasına dizer (grup içi sıra korunur).
    private void SortItems(List<string> order)
    {
        var sorted = St.Items.OrderBy(it => order.IndexOf(GroupOf(it))).ToList();
        if (sorted.SequenceEqual(St.Items)) return;
        St.Items.Clear();
        St.Items.AddRange(sorted);
    }

    private Page BuildData()
    {
        // eski sürümde araya karışmış değerler varsa grupları bir araya topla
        var before = St.Items.ToList();
        SortItems(GroupOrder());
        if (!before.SequenceEqual(St.Items)) _app.Changed();

        var p = new Page { AllowColumns = true };
        p.BeginBatch();
        var hint = new Note("");
        p.Add(hint);
        p.Wide(hint);
        _syncs.Add(() => hint.Text = St.Layout == Layouts.Custom
            ? "Oklarla sırayı değiştir, her değerin biçimini seç."
            : "Sıra ve biçim (sayı, çubuk, grafik, halka) Özel düzende seçilir.");

        var groups = new Dictionary<string, ItemGroup>();
        foreach (var g in GroupOrder())
        {
            string group = g;
            // satırlar gruptaki sıraya bağlı: k. satır her zaman gruptaki k. değeri gösterir
            int n = ItemsOf(group).Count;
            var box = new ItemGroup(Array.Find(DataGroups, x => x.Id == group).Title ?? group.ToUpperInvariant(), n);
            groups[group] = box;
            p.Add(box);
            box.Toggled += (pos, on) =>
            {
                if (ItemAt(group, pos) is not OverlayItem it) return;
                it.On = on;
                _app.Changed(hub: true);
            };
            box.StylePicked += (pos, v) =>
            {
                if (ItemAt(group, pos) is not OverlayItem it) return;
                it.Style = v;
                _app.Changed();
            };
            box.ItemMoved += (pos, d) => MoveItem(group, pos, d);
            box.GroupMoved += d => p.Morph(() => MoveGroup(p, groups, group, d));
            _syncs.Add(() =>
            {
                var items = ItemsOf(group);
                bool custom = St.Layout == Layouts.Custom;
                int shown = 0, on = 0;
                for (int k = 0; k < n; k++)
                {
                    if (k >= items.Count) { box.SetRow(k, "", false, 0, true); continue; }
                    var it = items[k];
                    bool hide = !custom && !Metrics.InPresets(it.Id);
                    box.SetRow(k, ShortName(it.Id), it.On, it.Style, hide);
                    if (hide) continue;
                    shown++;
                    if (it.On) on++;
                }
                var order = GroupOrder();
                int gi = order.IndexOf(group);
                box.SetGroup($"{on}/{shown}", custom, gi > 0, gi >= 0 && gi < order.Count - 1);
                // hazır düzenlerde hiçbir değeri kullanılmayan grup (ör. saat) tamamen gizlenir
                p.SetCollapsed(box, shown == 0);
            });

            if (group == "fps")
            {
                var fpsNote = new Note("");
                p.Add(fpsNote);
                _syncs.Add(() =>
                {
                    fpsNote.Text = !St.WantFps ? "" :
                        _app.Fps.Error is string err ? Lang.L("FPS ölçülemiyor: ") + err :
                        "FPS, öndeki oyunun DirectX 9–12 karelerinden ölçülür. Vulkan/OpenGL oyunlarda boş kalabilir.";
                    p.SetCollapsed(fpsNote, fpsNote.Text.Length == 0);
                });
            }
        }

        p.Add(new SectionHeader("SICAKLIK SINIRLARI"));
        p.Add(ToggleRow("Sınır geçilince bildir", () => St.Alerts, v => St.Alerts = v));
        p.Add(ThresholdRow("İşlemci", () => St.CpuWarn, v => St.CpuWarn = v, () => St.CpuHot, v => St.CpuHot = v));
        p.Add(ThresholdRow("Ekran kartı", () => St.GpuWarn, v => St.GpuWarn = v, () => St.GpuHot, v => St.GpuHot = v));
        p.Add(ThresholdRow("Diskler", () => St.DiskWarn, v => St.DiskWarn = v, () => St.DiskHot, v => St.DiskHot = v));
        p.Add(new Note("Sarı sınırı geçen değer sarıya, kırmızıyı geçen kırmızıya döner (°C)."));

        p.Add(new SectionHeader("SEÇENEKLER"));
        p.Add(ToggleRow("Donanım adları", () => St.ShowNames, v => St.ShowNames = v));
        p.EndBatch();
        return p;
    }

    /// Grubun içinde bir değeri bir yukarı/aşağı taşır.
    private void MoveItem(string group, int pos, int dir)
    {
        var items = ItemsOf(group);
        int j = pos + dir;
        if (pos < 0 || pos >= items.Count || j < 0 || j >= items.Count) return;
        int a = St.Items.IndexOf(items[pos]), b = St.Items.IndexOf(items[j]);
        (St.Items[a], St.Items[b]) = (St.Items[b], St.Items[a]);
        _app.Changed();
    }

    /// Bütün grubu bir öncekiyle/sonrakiyle yer değiştirir; sayfadaki bölümler de yer değiştirir.
    private void MoveGroup(Page p, Dictionary<string, ItemGroup> heads, string group, int dir)
    {
        var order = GroupOrder();
        int i = order.IndexOf(group), j = i + dir;
        if (i < 0 || j < 0 || j >= order.Count) return;
        string other = order[j];
        (order[i], order[j]) = (order[j], order[i]);
        SortItems(order);
        if (heads.TryGetValue(group, out var ha) && heads.TryGetValue(other, out var hb)) p.SwapBlocks(ha, hb);
        _app.Changed();
    }

    private Row ThresholdRow(string title, Func<int> getWarn, Action<int> setWarn, Func<int> getHot, Action<int> setHot)
    {
        var warn = new Stepper { Min = 30, Max = 109, Suffix = "°", ValueColor = Ui.Warm };
        var hot = new Stepper { Min = 31, Max = 110, Suffix = "°", ValueColor = Ui.Hot };
        warn.ValueChanged += v =>
        {
            setWarn(v);
            if (getHot() <= v) setHot(v + 1);
            _app.Changed();
        };
        hot.ValueChanged += v =>
        {
            setHot(v);
            if (getWarn() >= v) setWarn(v - 1);
            _app.Changed();
        };
        _syncs.Add(() => { warn.Value = getWarn(); hot.Value = getHot(); });
        return new Row(title, null, new Pair(warn, hot));
    }

    // ================= Performans =================

    private Page BuildPerformance()
    {
        var p = new Page { MaxWidth = 1040 };
        var mode = new Segmented("Özet", "Tüm sensörler") { SelectedIndex = 0 };
        var reset = new UiButton("Min/maks sıfırla");
        p.Add(new HStack(mode) { RightControl = reset });

        _dash = new Dashboard(_app);
        p.Add(_dash);

        _sensorList = new SensorList(_app);
        var filter = new Segmented(SensorList.Filters) { SelectedIndex = 0 };
        filter.Picked += i => _sensorList.Filter = i;
        var filterBar = new HStack(filter);
        var note = new Note("Anakart, fan ve voltaj değerleri sadece bu görünüm açıkken okunuyor.");
        p.Add(filterBar);
        p.Add(note);
        p.Add(_sensorList);

        void Apply()
        {
            if (!_showSensors) _dash.Reset(_app.Last);
            p.SetCollapsed(_dash, _showSensors);
            p.SetCollapsed(filterBar, !_showSensors);
            p.SetCollapsed(note, !_showSensors);
            p.SetCollapsed(_sensorList, !_showSensors);
            reset.Visible = !_showSensors;
            _app.Hub.WantAll = _showSensors;
            _app.Hub.Poke();
            if (_showSensors) _sensorList.Update(_app.Last.All);
            else _dash.Refresh(layoutMayChange: true);
        }
        mode.Picked += i => { _showSensors = i == 1; p.Morph(Apply); };
        reset.Click += (_, _) => { _app.Stats.Reset(); _dash.Invalidate(); };
        Apply();
        return p;
    }

    // ================= Ayarlar =================

    private Page BuildSettings()
    {
        var p = new Page { AllowColumns = true };
        p.BeginBatch();

        p.Add(new SectionHeader("GENEL"));
        {
            var lang = new Segmented("English", "Türkçe");
            lang.Picked += i =>
            {
                string code = i == 0 ? "en" : "tr";
                if (code == St.Language) return;
                BeginInvoke(new Action(() => _app.SetLanguage(code)));
            };
            _syncs.Add(() => lang.SelectedIndex = St.Language == "tr" ? 1 : 0);
            p.Add(new Row("Dil", null, lang));
        }
        int[] intervals = [500, 1000, 2000];
        p.Add(SegRow("Yenileme aralığı", ["0,5 sn", "1 sn", "2 sn"],
            () => Math.Max(0, Array.IndexOf(intervals, St.IntervalMs)),
            i => St.IntervalMs = intervals[i], hub: true));
        p.Add(SegRow("Sıcaklık birimi", ["°C", "°F"], () => St.Fahrenheit ? 1 : 0, i => St.Fahrenheit = i == 1));
        {
            var t = new Toggle();
            t.CheckedChanged += (_, _) => _app.SetAutostart(t.Checked);
            _syncs.Add(() => t.Checked = _app.AutostartOn);
            p.Add(new Row("Windows açılınca başlat", null, t));
        }
        p.Add(ToggleRow("Pencereyi açmadan başlat", () => St.StartMinimized, v => St.StartMinimized = v));
        p.Add(ToggleRow("Açılış ekranı", () => St.Splash, v => St.Splash = v));

        p.Add(new SectionHeader("ARAYÜZ"));
        {
            var tone = new Segmented(Ui.Tones.Select(t => t.Name).ToArray());
            // pencere kendi olayının içinde kapanmasın diye yeniden kurmayı sonraya bırakıyoruz
            tone.Picked += i => { St.UiTone = Ui.Tones[i].Id; BeginInvoke(new Action(() => _app.ApplyUiLook(rebuild: true))); };
            _syncs.Add(() => tone.SelectedIndex = Math.Max(0, Array.FindIndex(Ui.Tones, t => t.Id == St.UiTone)));
            p.Add(new Row("Renk tonu", null, tone));

            var acc = new AccentPicker();
            acc.Picked += v => { St.UiAccent = v; _app.ApplyUiLook(rebuild: false); };
            _syncs.Add(() => acc.Value = St.UiAccent);
            p.Add(new Row("Vurgu rengi", null, acc));

            int[] scales = [90, 100, 110, 125];
            var size = new Segmented("%90", "%100", "%110", "%125");
            size.Picked += i =>
            {
                if (St.UiScale == scales[i]) return;
                St.UiScale = scales[i];
                BeginInvoke(new Action(() => _app.ApplyUiLook(rebuild: true)));
            };
            _syncs.Add(() => size.SelectedIndex = Math.Max(0, Array.IndexOf(scales, St.UiScale)));
            p.Add(new Row("Yazı ve öğe boyutu", null, size));

            var corners = new Segmented("Keskin", "Normal", "Yuvarlak");
            corners.Picked += i => { St.UiCorners = i; _app.ApplyUiLook(rebuild: false); };
            _syncs.Add(() => corners.SelectedIndex = St.UiCorners);
            p.Add(new Row("Köşeler", null, corners));
        }
        p.Add(SegRow("Animasyonlar", ["Kapalı", "Hızlı", "Normal", "Yavaş"], () => St.AnimSpeed, i => St.AnimSpeed = i));
        p.Add(ToggleRow("Önizleme paneli", () => St.ShowPreview, v => St.ShowPreview = v));
        p.Add(ToggleRow("Üst şeritte canlı değerler", () => St.ShowReadouts, v => St.ShowReadouts = v));
        p.Add(ToggleRow("Bu pencere hep üstte", () => St.MainTopMost, v => St.MainTopMost = v));

        p.Add(new SectionHeader("KISAYOLLAR"));
        p.Add(HotkeyRow("Overlay'i aç / kapat", 0, () => St.HkToggle, v => St.HkToggle = v));
        p.Add(HotkeyRow("Taşımaya izin ver", 1, () => St.HkLock, v => St.HkLock = v));
        p.Add(HotkeyRow("Sonraki düzen", 2, () => St.HkLayout, v => St.HkLayout = v));
        p.Add(ButtonRow("Varsayılan kısayollar", null, "Geri al", () =>
        {
            St.HkToggle = Settings.DefaultHkToggle;
            St.HkLock = Settings.DefaultHkLock;
            St.HkLayout = Settings.DefaultHkLayout;
            _app.Changed(hotkeys: true);
        }));
        p.Add(new Note("Kutuya tıklayıp yeni tuşlara bas. Backspace siler, Esc vazgeçer."));

        p.Add(new SectionHeader("DİĞER"));
        p.Add(ButtonRow("Kurulum", "İlk açılıştaki soruları yeniden sorar", "Başlat",
            () => BeginInvoke(new Action(_app.ShowSetup))));
        p.Add(ButtonRow("Ayar dosyası", Settings.Dir, "Klasörü aç", _app.OpenSettingsFolder));
        p.Add(ConfirmRow("Overlay görünümünü sıfırla", "Konum ve kısayollar değişmez", "Sıfırla",
            () => { St.ResetLooks(); _app.Changed(hub: true); }));
        p.Add(ButtonRow("Uygulamayı kapat", "Overlay de kapanır", "Kapat", _app.Exit, danger: true));
        p.EndBatch();
        return p;
    }

    private Row HotkeyRow(string title, int index, Func<int> get, Action<int> set)
    {
        var box = new HotkeyBox();
        box.ValueChanged += v => { set(v); _app.Changed(hotkeys: true); };
        _syncs.Add(() =>
        {
            box.Value = get();
            box.Failed = !_app.HotkeyOk[index];
            box.Invalidate();
        });
        return new Row(title, null, box);
    }
}

/// Kontrolleri yan yana dizen satır; Right verilirse en sağa yaslanır.
internal sealed class HStack : Panel
{
    private readonly Control[] _left;
    private Control? _right;

    public HStack(params Control[] left)
    {
        _left = left;
        BackColor = Ui.Bg;
        Controls.AddRange(left);
        Height = left.Length == 0 ? Ui.S(this, 28) : left.Max(c => c.Height) + Ui.S(this, 8);
    }

    public Control? RightControl
    {
        get => _right;
        set
        {
            if (_right != null) Controls.Remove(_right);
            _right = value;
            if (value != null)
            {
                Controls.Add(value);
                Height = Math.Max(Height, value.Height + Ui.S(this, 8));
            }
            PerformLayout();
        }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (_left == null) return;
        int x = 0;
        foreach (var c in _left)
        {
            c.Location = new Point(x, (Height - c.Height) / 2);
            x += c.Width + Ui.S(this, 8);
        }
        if (_right != null) _right.Location = new Point(Width - _right.Width, (Height - _right.Height) / 2);
    }
}
