using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ShowMyTemps;

/// Connects everything: sensors -> overlay and window, settings -> sensors, tray icon, hotkeys, alerts.
sealed class App : Application
{
    const string ShowEvent = @"Local\ShowMyTemps.Show";

    [STAThread]
    static void Main()
    {
        using var single = new Mutex(true, @"Local\ShowMyTemps.Overlay", out bool first);
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEvent);
        if (!first) { showEvent.Set(); return; } // already running: that copy opens its window
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log(e.ExceptionObject);
        var app = new App();
        app.Startup += (_, _) => app.Begin();
        new Thread(() => { while (showEvent.WaitOne()) app.Dispatcher.BeginInvoke(app.OpenWindow); }) { IsBackground = true }.Start();
        app.Run();
    }

    public readonly Settings Settings = Settings.Load();
    public readonly History History = new();
    public Reading Last = new();
    /// Highest value of everything since the app started.
    public readonly Dictionary<string, float> Peaks = [];
    public readonly SensorHub Hub = new();
    public OverlayWindow Overlay = null!;
    public readonly bool[] HotkeyOk = [true, true, true];

    /// A new reading arrived.
    public event Action? Updated;

    Forms.NotifyIcon? _tray;
    MainWindow? _window;
    SplashWindow? _splash;
    DispatcherTimer _save = null!;
    readonly Dictionary<string, DateTime> _alerted = [];
    bool _errorShown;

    public App()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/ShowMyTemps;component/UI/Styles.xaml", UriKind.Relative) });
        DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            Log(e.Exception);
            if (_errorShown) return; // an error in drawing would otherwise repeat every second
            _errorShown = true;
            MessageBox.Show(e.Exception.Message + "\n\n" + LogPath, "ShowMyTemps", MessageBoxButton.OK, MessageBoxImage.Warning);
        };
    }

    static string LogPath => Path.Combine(Settings.Dir, "crash.log");
    static void Log(object error)
    {
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] v2\n{error}\n\n");
        }
        catch { }
    }

    /// Called by Main and not by WPF, so the self-check can create an App without starting the sensors and overlay.
    void Begin()
    {
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        Lang.Turkish = Settings.Language == "tr";
        ApplyTheme();
        _save = new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, (_, _) => SaveNow(), Dispatcher) { IsEnabled = false };

        Overlay = new OverlayWindow(this);
        new WindowInteropHelper(Overlay).EnsureHandle(); // hotkeys need it even while the overlay is hidden
        Overlay.Hotkey += i => { if (i == 0) ToggleOverlay(); else if (i == 1) { Overlay.Movable = !Overlay.Movable; } else NextDesign(); };
        RegisterHotkeys();

        _tray = new Forms.NotifyIcon { Text = "ShowMyTemps", Visible = true, Icon = new System.Drawing.Icon(typeof(App).Assembly.GetManifestResourceStream("app.ico")!, 16, 16) };
        _tray.MouseClick += (_, a) => { if (a.Button == Forms.MouseButtons.Left) OpenWindow(); };
        BuildTrayMenu();

        Hub.Updated += r => Dispatcher.BeginInvoke(() => OnReading(r));
        ApplyToHub();
        Hub.Start();
        Overlay.Refresh();
        if (Settings.StartHidden) return;
        if (!Settings.Splash) { OpenWindow(); return; }
        _splash = new SplashWindow(this);
        ApplyToHub();
        _splash.Closed += (_, _) => { _splash = null; OpenWindow(); };
        _splash.Show();
    }

    void OnReading(Reading r)
    {
        Last = r;
        History.Add(r);
        foreach (var (id, v) in r.Values) Peaks[id] = Math.Max(v, Peaks.GetValueOrDefault(id, v));
        Overlay.Refresh();
        Updated?.Invoke();
        CheckAlerts(r);
    }

    /// Call after any change to Settings.
    public void Changed()
    {
        ApplyToHub();
        Overlay.Refresh();
        _save.Stop();
        _save.Start();
    }

    void SaveNow()
    {
        _save.Stop();
        try { Settings.Save(); } catch (Exception ex) { Log(ex); }
    }

    /// The window shows everything while it is open; otherwise only what the overlay and alerts need is read.
    public void ApplyToHub()
    {
        bool all = _window != null || _splash != null;
        var groups = all ? Metrics.Groups.ToHashSet() : Metrics.All.Where(m => Settings.Items.Contains(m.Id)).Select(m => m.Group).ToHashSet();
        if (Settings.Alerts) groups.UnionWith(Settings.Limits.Keys);
        Hub.Groups = groups;
        Hub.IntervalMs = Settings.IntervalMs;
        if (groups.Contains("fps")) Hub.Fps.Start(); else Hub.Fps.Stop();
    }

    public void ApplyTheme()
    {
        ThemeMode = Settings.AppTheme switch { "Light" => ThemeMode.Light, "Dark" => ThemeMode.Dark, _ => ThemeMode.System };
        foreach (var key in _painted) Resources.Remove(key);
        _painted.Clear();
        if (Settings.WindowsAccent) return;

        // the orange of the instruments instead of the Windows accent; resources set here win over the ones in the theme
        void Paint(object key, string color, double opacity = 1)
        {
            Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)) { Opacity = opacity };
            _painted.Add(key);
        }
        var accents = new[]
        {
            SystemColors.AccentColor, SystemColors.AccentColorLight1, SystemColors.AccentColorLight2, SystemColors.AccentColorLight3,
            SystemColors.AccentColorDark1, SystemColors.AccentColorDark2, SystemColors.AccentColorDark3,
        };
        void Walk(ResourceDictionary d)
        {
            foreach (var key in d.Keys)
                if (d[key] is SolidColorBrush b && accents.Contains(b.Color)) Paint(key, "#FF7F45", b.Opacity);
            foreach (var m in d.MergedDictionaries) Walk(m);
        }
        foreach (var d in Resources.MergedDictionaries) Walk(d);
        foreach (var key in new[] { "TextOnAccentFillColorPrimaryBrush", "ToggleButtonForegroundChecked", "ToggleButtonForegroundCheckedPointerOver", "ToggleButtonForegroundCheckedPressed", "AccentButtonForeground", "AccentButtonForegroundPointerOver", "AccentButtonForegroundPressed" })
            Paint(key, "#1E0E06");
    }

    readonly List<object> _painted = [];

    public void ToggleOverlay() { Settings.Shown = !Settings.Shown; Changed(); _window?.Sync(); }
    void NextDesign() { Settings.Design = OverlayView.Order[(Array.IndexOf(OverlayView.Order, Settings.Design) + 1) % OverlayView.Order.Length]; Changed(); _window?.Sync(); }

    public void OpenWindow()
    {
        if (_splash != null) { _splash.Finish(); return; } // opens the window when it is gone
        if (_window == null)
        {
            _window = new MainWindow(this);
            _window.Closed += (_, _) =>
            {
                _window = null;
                Hub.Everything = false;
                Overlay.Movable = false;
                Changed();
                if (Settings.TrayHintShown) return;
                Settings.TrayHintShown = true;
                Notify(Lang.L("Still running. Click the tray icon to open it again.", "Çalışmaya devam ediyor. Açmak için tepsi simgesine tıkla."));
            };
            ApplyToHub();
            Hub.Poke();
            _window.Show();
        }
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    public void SetLanguage(string code)
    {
        Settings.Language = code;
        Lang.Turkish = code == "tr";
        BuildTrayMenu();
        Changed();
        _window?.Rebuild();
    }

    void BuildTrayMenu()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Lang.L("Open", "Aç"), null, (_, _) => OpenWindow());
        menu.Items.Add(Lang.L("Show / hide overlay", "Overlay'i göster / gizle"), null, (_, _) => ToggleOverlay());
        menu.Items.Add(Lang.L("Next design", "Sonraki tasarım"), null, (_, _) => NextDesign());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(Lang.L("Quit", "Kapat"), null, (_, _) => Quit());
        _tray!.ContextMenuStrip?.Dispose();
        _tray.ContextMenuStrip = menu;
    }

    public void RegisterHotkeys()
    {
        for (int i = 0; i < 3; i++)
        {
            Win32.UnregisterHotKey(Overlay.Handle, i);
            int k = Settings.Hotkeys[i];
            uint mods = ((k & 0x40000) != 0 ? 1u : 0) | ((k & 0x20000) != 0 ? 2u : 0) | ((k & 0x10000) != 0 ? 4u : 0) | 0x4000; // no auto-repeat
            HotkeyOk[i] = k == 0 || Win32.RegisterHotKey(Overlay.Handle, i, mods, (uint)k & 0xFFFF);
        }
    }

    void CheckAlerts(Reading r)
    {
        if (!Settings.Alerts) return;
        foreach (var m in Metrics.All.Where(m => Settings.Heat(m, r[m.Id]) == 2))
        {
            if (_alerted.TryGetValue(m.Group, out var t) && DateTime.UtcNow - t < TimeSpan.FromMinutes(5)) continue;
            _alerted[m.Group] = DateTime.UtcNow;
            var (n, u) = Metrics.Format(m, r[m.Id], Settings.Fahrenheit);
            Notify($"{Metrics.GroupName(m.Group)}: {m.Name} {n}{u}");
        }
    }

    void Notify(string text) => _tray?.ShowBalloonTip(4000, "ShowMyTemps", text, Forms.ToolTipIcon.Info);

    public void Quit()
    {
        SaveNow();
        _tray?.Dispose();
        Hub.Dispose();
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e) { SaveNow(); Hub.Fps.Stop(); base.OnSessionEnding(e); }
}
