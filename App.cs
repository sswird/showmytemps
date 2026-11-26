using System.Diagnostics;
using ShowMyTemps.UI;

namespace ShowMyTemps;

/// Uygulamanın merkezi: sensörler, overlay, tepsi simgesi ve ayar penceresi buradan yönetilir.
/// Ayar penceresi kapatılınca bellekten tamamen atılır; arka planda sadece overlay yaşar.
internal sealed class App : ApplicationContext
{
    public const string ShowEventName = @"Local\ShowMyTemps.Show";

    public Settings St { get; }
    public SensorHub Hub { get; }
    public OverlayForm Overlay { get; }
    public TrayMenu Tray { get; }
    public Snapshot Last { get; private set; } = new();
    public History History { get; } = new();
    public SessionStats Stats { get; } = new();
    public bool AutostartOn { get; private set; }

    /// Ayar penceresi açıkken overlay sürüklenebilir; kapanınca (kilitliyse) tıklamalar yine oyuna geçer.
    public bool MoveMode { get; private set; }
    public bool ClickThrough => St.Locked && !MoveMode;

    public void SetMoveMode(bool on)
    {
        if (MoveMode == on) return;
        MoveMode = on;
        Overlay.ApplyLock();
        Overlay.Redraw();
    }
    public bool[] HotkeyOk { get; private set; } = [true, true, true];

    /// UI thread'inde, her yeni sensör okumasında.
    public event Action? SnapshotArrived;
    /// UI thread'inde, her ayar değişikliğinde (pencere kendi kontrollerini eşitlesin diye).
    public event Action? SettingsChanged;

    private readonly SynchronizationContext _ui;
    private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 700 };
    private readonly EventWaitHandle _showSignal;
    private MainWindow? _main;
    private bool _exiting, _splashing;

    /// Ön plandaki oyunun FPS'ini ölçer (sadece bir FPS değeri açıkken çalışır).
    public FpsMonitor Fps { get; } = new();

    public App(Settings st)
    {
        St = st;
        Lang.Apply(st.Language);
        ApplyMotion(st);
        ApplyUi(st);
        Hub = new SensorHub { Fps = Fps };
        ApplyHubFlags();

        Overlay = new OverlayForm(this); // ilk Control: WinForms senkronizasyon bağlamını kurar
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        Tray = new TrayMenu(this);

        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); St.Save(); };
        Hub.Updated += OnHubUpdated;

        Hub.Start();
        UpdateFps();

        Task.Run(() =>
        {
            bool on = Autostart.IsEnabled();
            Post(() => { AutostartOn = on; SettingsChanged?.Invoke(); });
        });

        // ikinci kez çalıştırılınca mevcut pencereyi öne getir
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        new Thread(() =>
        {
            while (_showSignal.WaitOne())
            {
                if (_exiting) break;
                Post(ShowMain);
            }
        }) { IsBackground = true, Name = "show-signal" }.Start();

        // ilk çalıştırmada (ya da kurulum hiç yapılmadıysa) pencere her durumda açılır
        bool showWindow = !st.StartMinimized || st.IsFirstRun || !st.SetupDone;
        if (showWindow && st.Splash)
        {
            // açılış ekranı ~3 sn; bu sırada sensörler arkada hazırlanır
            _splashing = true;
            var splash = new SplashForm(this);
            splash.Finished += () =>
            {
                _splashing = false;
                Overlay.Show();
                ShowStart();
            };
            splash.Show();
        }
        else
        {
            Overlay.Show();
            if (showWindow) ShowStart();
        }
    }

    /// Kurulum yapılmadıysa önce sorular, sonra ana pencere.
    private void ShowStart()
    {
        if (!St.SetupDone) ShowSetup();
        else ShowMain();
    }

    private SetupForm? _setup;

    /// İlk açılış kurulumu (Ayarlar'dan yeniden de başlatılabilir).
    public void ShowSetup()
    {
        if (_exiting || _splashing) return;
        if (_setup is { IsDisposed: false })
        {
            _setup.Activate();
            return;
        }
        _main?.Close();
        _setup = new SetupForm(this);
        _setup.FormClosed += (_, _) =>
        {
            _setup = null;
            if (_exiting) return;
            St.SetupDone = true;
            QueueSave();
            SetMoveMode(false);
            ShowMain();
        };
        _setup.Show();
        SetMoveMode(true); // kurulum açıkken overlay görünür kalsın (canlı önizleme)
    }

    /// FPS ölçer sadece bir FPS değeri açıkken çalışsın (ETW oturumu boşuna açık kalmasın).
    private void UpdateFps()
    {
        if (St.WantFps)
        {
            if (!Fps.Running) Task.Run(Fps.Start);
        }
        else if (Fps.Running) Fps.Stop();
    }

    private void Post(Action a)
    {
        try { _ui.Post(_ => { if (!_exiting) a(); }, null); }
        catch { }
    }

    private void OnHubUpdated(Snapshot s) => Post(() =>
    {
        Last = s;
        History.Push(s);
        Stats.Push(s);
        CheckAlerts(s);
        Tray.UpdateTooltip(s);
        Overlay.OnData();
        SnapshotArrived?.Invoke();
    });

    // ================= sıcaklık bildirimleri =================

    private DateTime _cpuAlert, _gpuAlert;

    /// Kırmızı eşik aşılınca tepsi bildirimi; aynı bileşen için en fazla 3 dakikada bir.
    private void CheckAlerts(Snapshot s)
    {
        if (!St.Alerts || !s.Ready) return;
        var now = DateTime.Now;
        if (s.CpuTemp is float c && c >= St.CpuHot && now - _cpuAlert > TimeSpan.FromMinutes(3))
        {
            _cpuAlert = now;
            Tray.Balloon(Lang.F("İşlemci {0}°C", c.ToString("0")), Lang.F("Kırmızı sınırı ({0}°C) geçti.", St.CpuHot));
        }
        if (s.GpuTemp is float g && g >= St.GpuHot && now - _gpuAlert > TimeSpan.FromMinutes(3))
        {
            _gpuAlert = now;
            Tray.Balloon(Lang.F("Ekran kartı {0}°C", g.ToString("0")), Lang.F("Kırmızı sınırı ({0}°C) geçti.", St.GpuHot));
        }
    }

    // ================= ayar değişiklikleri =================

    /// Herhangi bir ayar değiştiğinde çağrılır: overlay yeniden çizilir, kayıt ertelenerek yapılır.
    public void Changed(bool hub = false, bool hotkeys = false)
    {
        if (hub)
        {
            ApplyHubFlags();
            UpdateFps();
            Hub.Poke();
        }
        if (hotkeys) RegisterHotkeys();
        ApplyMotion(St);
        Overlay.Redraw();
        SettingsChanged?.Invoke();
        QueueSave();
    }

    private static void ApplyMotion(Settings st)
    {
        Motion.Enabled = st.AnimSpeed > 0;
        Motion.Speed = st.AnimSpeed switch { 1 => 0.65f, 3 => 1.5f, _ => 1f };
    }

    public void QueueSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void RegisterHotkeys() => HotkeyOk = Overlay.RegisterHotkeys();

    private void ApplyHubFlags()
    {
        Hub.IntervalMs = St.IntervalMs;
        Hub.WantCpu = St.ShowCpu;
        Hub.WantGpu = St.ShowGpu;
        Hub.WantRam = St.ShowRam;
        Hub.WantDisk = St.ShowDisk;
        Hub.WantNet = St.ShowNet;
    }

    // ================= komutlar =================

    public void ToggleOverlay()
    {
        Overlay.SetShown(!Overlay.IsShown);
        SettingsChanged?.Invoke();
    }

    public void ToggleLock()
    {
        St.Locked = !St.Locked;
        Overlay.ApplyLock();
        Changed();
    }

    // düzen/tema/tasarım değişince overlay eski görüntüyü söndürüp yenisini getirir (boyut sıçramasın)
    public void ToggleLayout()
    {
        Overlay.Swap();
        // menülerdeki sırayla: benzer düzenler art arda gelir
        int i = Array.IndexOf(Layouts.MenuOrder, St.Layout);
        St.Layout = Layouts.MenuOrder[(i + 1) % Layouts.MenuOrder.Length];
        Changed();
    }

    public void SetLayout(int layout)
    {
        if (St.Layout != layout) Overlay.Swap();
        St.Layout = layout;
        Changed();
    }

    public void ApplyPreset(Preset p)
    {
        Overlay.Swap();
        p.Apply(St);
        Changed(hub: true);
    }

    public void ApplyTheme(Theme t)
    {
        if (St.Theme != t.Id) Overlay.Swap();
        St.Theme = t.Id;
        St.Font = "";
        St.Background = t.SuggestedBackground;
        St.TextFx = t.SuggestedShadow ? 1 : 0;
        Changed();
    }

    public void SetAutostart(bool on)
    {
        if (Autostart.Set(on)) AutostartOn = on;
        else MessageBox.Show(Lang.L("Görev Zamanlayıcı kaydı oluşturulamadı."), "ShowMyTemps",
            MessageBoxButtons.OK, MessageBoxIcon.Warning);
        SettingsChanged?.Invoke();
    }

    public void OpenSettingsFolder()
    {
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Settings.Dir}\"") { UseShellExecute = true });
        }
        catch { }
    }

    /// Arayüz tonu/vurgusu değişince: palet güncellenir, pencere aynı sayfada yeniden kurulur.
    private static void ApplyUi(Settings st)
    {
        Ui.Scale = st.UiScale / 100f;
        Ui.Roundness = st.UiCorners switch { 0 => 0.3f, 2 => 1.8f, _ => 1f };
        Ui.ApplyLook(st.UiTone, st.UiAccent);
    }

    /// Dil değişince: sözlük, sayı biçimi, tepsi menüsü ve pencere yeniden kurulur.
    public void SetLanguage(string code)
    {
        St.Language = code;
        St.DecimalDot = St.PercentAfter = code != "tr";
        Lang.Apply(code);
        Changed();
        ApplyUiLook(rebuild: true);
    }

    public void ApplyUiLook(bool rebuild)
    {
        ApplyUi(St);
        QueueSave();
        if (_main == null || _main.IsDisposed) return;
        if (!rebuild)
        {
            _main.Invalidate(true);
            return;
        }
        int page = _main.CurrentPage;
        var bounds = _main.WindowState == FormWindowState.Normal ? _main.Bounds : _main.RestoreBounds;
        bool max = _main.WindowState == FormWindowState.Maximized;
        _reopening = true;
        _main.Close();
        _reopening = false;
        ShowMain();
        _main!.Bounds = bounds;
        if (max) _main.WindowState = FormWindowState.Maximized;
        _main.GoToPage(page);
    }

    private bool _reopening;

    public void ShowMain()
    {
        if (_exiting || _splashing) return;
        if (_setup is { IsDisposed: false })
        {
            _setup.Activate();
            return;
        }
        if (_main == null || _main.IsDisposed)
        {
            _main = new MainWindow(this);
            _main.FormClosed += (_, _) =>
            {
                _main = null;
                if (!_exiting) SetMoveMode(false);
                if (!_exiting && !_reopening && !St.TrayHintShown)
                {
                    St.TrayHintShown = true;
                    QueueSave();
                    Tray.Balloon(Lang.L("ShowMyTemps arka planda çalışıyor"),
                        Lang.L("Tekrar açmak için tepsideki simgeye tıkla."));
                }
                // pencerenin bıraktığı GDI/yönetilen nesneleri hemen geri ver
                if (!_reopening) GC.Collect(2, GCCollectionMode.Optimized, false);
            };
            _main.Show(); // OnShown içinde öne çekilir
            SetMoveMode(true);
        }
        else
        {
            _main.Show();
            _main.BringToFrontHard();
        }
    }

    public void Exit()
    {
        if (_exiting) return;
        _exiting = true;
        Hub.Updated -= OnHubUpdated;
        _main?.Close();
        Overlay.Close(); // konumu St'ye yazar
        Overlay.Dispose();
        _saveTimer.Stop();
        St.Save();
        Tray.Dispose();
        Hub.Dispose();
        Fps.Dispose();
        _showSignal.Set();
        ExitThread();
    }
}
