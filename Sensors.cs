using System.Diagnostics;
using LibreHardwareMonitor.Hardware;

namespace ShowMyTemps;

/// "Sensörler" sayfası için tek bir sensör satırı.
internal readonly record struct SensorRow(
    string Hardware, HardwareType HwType, SensorType Type, string Name, float? Value, float? Min, float? Max);

internal sealed class DiskReading
{
    public string Name = "";
    public float? Temp, Read, Write, Activity, Used;
}

/// Tek bir okuma turunun değişmez sonucu. UI thread'ine bu nesne gider.
internal sealed class Snapshot
{
    public bool Ready;
    public string? Error;

    public string CpuName = "";
    public float? CpuTemp, CpuLoad, CpuClock, CpuPower;

    public string GpuName = "";
    public float? GpuTemp, GpuHotspot, GpuLoad, GpuClock, GpuPower, GpuFan, VramUsed, VramTotal;

    public float? RamUsed, RamTotal, RamLoad;

    public DiskReading[] Disks = [];

    public float? NetDown, NetUp;

    /// Ön plandaki uygulamanın FPS'i ve kare süresi (FpsMonitor açıksa).
    public float? Fps, FrameMs, FpsLow;

    /// Sadece "Sensörler" sayfası açıkken doldurulur.
    public SensorRow[]? All;

    /// İki okuma arasında ara değer: overlay ve pano sayıları zıplamasın, yeni değere kaysın.
    public static Snapshot Lerp(Snapshot a, Snapshot b, float t)
    {
        if (t >= 1 || !a.Ready) return b;
        static float? L(float? x, float? y, float t) => x is float p && y is float q ? p + (q - p) * t : y;
        var r = new Snapshot
        {
            Ready = b.Ready, Error = b.Error, CpuName = b.CpuName, GpuName = b.GpuName, All = b.All,
            CpuTemp = L(a.CpuTemp, b.CpuTemp, t), CpuLoad = L(a.CpuLoad, b.CpuLoad, t),
            CpuClock = L(a.CpuClock, b.CpuClock, t), CpuPower = L(a.CpuPower, b.CpuPower, t),
            GpuTemp = L(a.GpuTemp, b.GpuTemp, t), GpuHotspot = L(a.GpuHotspot, b.GpuHotspot, t),
            GpuLoad = L(a.GpuLoad, b.GpuLoad, t), GpuClock = L(a.GpuClock, b.GpuClock, t),
            GpuPower = L(a.GpuPower, b.GpuPower, t), GpuFan = L(a.GpuFan, b.GpuFan, t),
            VramUsed = L(a.VramUsed, b.VramUsed, t), VramTotal = b.VramTotal,
            RamUsed = L(a.RamUsed, b.RamUsed, t), RamTotal = b.RamTotal, RamLoad = L(a.RamLoad, b.RamLoad, t),
            NetDown = L(a.NetDown, b.NetDown, t), NetUp = L(a.NetUp, b.NetUp, t),
            Fps = L(a.Fps, b.Fps, t), FrameMs = L(a.FrameMs, b.FrameMs, t), FpsLow = L(a.FpsLow, b.FpsLow, t),
        };
        if (a.Disks.Length == b.Disks.Length)
        {
            r.Disks = new DiskReading[b.Disks.Length];
            for (int i = 0; i < b.Disks.Length; i++)
            {
                DiskReading x = a.Disks[i], y = b.Disks[i];
                r.Disks[i] = new DiskReading
                {
                    Name = y.Name, Temp = L(x.Temp, y.Temp, t), Read = L(x.Read, y.Read, t),
                    Write = L(x.Write, y.Write, t), Activity = L(x.Activity, y.Activity, t), Used = y.Used,
                };
            }
        }
        else r.Disks = b.Disks;
        return r;
    }
}

/// LibreHardwareMonitor üstünde ince bir katman. Sensörler bir kez bulunur, sonra
/// her turda sadece ilgili donanım güncellenip değerler okunur.
internal sealed class SensorHub : IDisposable
{
    public event Action<Snapshot>? Updated;

    public volatile int IntervalMs = 1000;
    public volatile bool WantCpu = true, WantGpu = true, WantRam = true, WantDisk = true, WantNet = true;
    /// true iken tüm donanım (anakart, fanlar, voltajlar dahil) güncellenir ve listelenir.
    public volatile bool WantAll;

    /// FPS ölçer (açıksa her okumada ön plandaki uygulamanın FPS'i eklenir).
    public FpsMonitor? Fps;

    private readonly Thread _thread;
    private readonly AutoResetEvent _wake = new(false);
    private volatile bool _stop;
    private volatile bool _dirty = true;
    private Computer? _pc;

    // bağlanmış sensörler
    private string _cpuName = "", _gpuName = "";
    private IHardware? _cpu;
    private ISensor? _cpuTemp, _cpuLoad, _cpuPower, _cpuClockAvg;
    private ISensor[] _cpuCoreClocks = [];

    private IHardware? _gpu;
    private ISensor? _gpuTemp, _gpuHot, _gpuLoad, _gpuClock, _gpuPower, _gpuFan, _vramUsed, _vramTotal;

    private readonly List<IHardware> _ramHw = [];
    private ISensor? _ramLoad, _ramUsed, _ramAvail;

    private readonly List<(IHardware hw, string name, ISensor? temp, ISensor? read, ISensor? write, ISensor? act, ISensor? used)> _disks = [];
    private readonly List<(IHardware hw, ISensor? down, ISensor? up)> _nics = [];

    public SensorHub()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "sensors", Priority = ThreadPriority.BelowNormal };
    }

    public void Start() => _thread.Start();

    public void Poke() => _wake.Set();

    private void Run()
    {
        try
        {
            _pc = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = true,
                IsStorageEnabled = true,
                IsNetworkEnabled = true,
                IsMotherboardEnabled = true,  // fanlar, voltajlar: sadece Sensörler sayfası açıkken okunur
                IsControllerEnabled = true,   // AIO / fan kontrolcüleri
            };
            _pc.HardwareAdded += _ => _dirty = true;
            _pc.HardwareRemoved += _ => _dirty = true;
            _pc.Open();

            // bazı sensörler (özellikle AMD CPU) ilk güncellemeden sonra ortaya çıkıyor
            foreach (var hw in _pc.Hardware) SafeUpdate(hw);
        }
        catch (Exception ex)
        {
            Updated?.Invoke(new Snapshot { Error = ex.Message });
            return;
        }

        long tick = 0;
        var sw = new Stopwatch();
        while (!_stop)
        {
            sw.Restart();

            if (_dirty || (tick % 30 == 15 && NeedsRebind()))
            {
                _dirty = false;
                Bind();
            }

            UpdateHardware(tick);
            Snapshot snap;
            try { snap = Read(); }
            catch (Exception ex) { snap = new Snapshot { Error = ex.Message }; }
            Updated?.Invoke(snap);

            tick++;
            int wait = IntervalMs - (int)sw.ElapsedMilliseconds;
            _wake.WaitOne(Math.Max(100, wait));
        }
    }

    private bool NeedsRebind() =>
        (_cpu != null && _cpuTemp == null) || (_gpu != null && _gpuTemp == null) || _ramLoad == null;

    private void UpdateHardware(long tick)
    {
        if (WantAll && _pc != null)
        {
            foreach (var hw in _pc.Hardware) SafeUpdate(hw);
            return;
        }
        if (WantCpu && _cpu != null) SafeUpdate(_cpu);
        if (WantGpu && _gpu != null) SafeUpdate(_gpu);
        if (WantRam) foreach (var hw in _ramHw) SafeUpdate(hw);

        // disk SMART okuması daha pahalı: hızlı yenilemede her turda yapma
        int diskEvery = Math.Max(1, 1000 / Math.Max(1, IntervalMs));
        if (WantDisk && tick % diskEvery == 0) foreach (var d in _disks) SafeUpdate(d.hw);

        if (WantNet) foreach (var n in _nics) SafeUpdate(n.hw);
    }

    private static void SafeUpdate(IHardware hw)
    {
        try
        {
            hw.Update();
            foreach (var sub in hw.SubHardware) sub.Update();
        }
        catch { }
    }

    // ---------- sensör eşleme ----------

    private void Bind()
    {
        if (_pc == null) return;
        var all = _pc.Hardware.ToArray();

        // CPU
        _cpu = all.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
        if (_cpu != null)
        {
            _cpuName = ShortCpuName(_cpu.Name);
            _cpuTemp = Find(_cpu, SensorType.Temperature,
                           "Core (Tctl/Tdie)", "CPU Package", "Core (Tctl)", "Core Max", "Core Average", "CPU Cores")
                       ?? All(_cpu).FirstOrDefault(s => s.SensorType == SensorType.Temperature
                                                        && !s.Name.Contains("Distance", StringComparison.OrdinalIgnoreCase));
            _cpuLoad = Find(_cpu, SensorType.Load, "CPU Total");
            _cpuPower = Find(_cpu, SensorType.Power, "Package", "CPU Package", "CPU Cores");
            _cpuClockAvg = Find(_cpu, SensorType.Clock, "Cores (Average)");
            _cpuCoreClocks = All(_cpu)
                .Where(s => s.SensorType == SensorType.Clock
                            && s.Name.StartsWith("Core #", StringComparison.Ordinal)
                            && !s.Name.Contains("Effective", StringComparison.Ordinal))
                .ToArray();
        }

        // GPU: ayrık kart > entegre. Aynı tipte birden fazlaysa VRAM'i büyük olan.
        _gpu = all
            .Where(h => h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
            .OrderByDescending(h => h.HardwareType switch
            {
                HardwareType.GpuNvidia => 3,
                HardwareType.GpuAmd => 2,
                _ => 1
            })
            .ThenByDescending(h => Find(h, SensorType.SmallData, "GPU Memory Total")?.Value
                                   ?? Find(h, SensorType.SmallData, "D3D Dedicated Memory Total")?.Value ?? 0)
            .FirstOrDefault();
        if (_gpu != null)
        {
            _gpuName = ShortGpuName(_gpu.Name);
            _gpuTemp = Find(_gpu, SensorType.Temperature, "GPU Core");
            _gpuHot = Find(_gpu, SensorType.Temperature, "GPU Hot Spot");
            _gpuLoad = Find(_gpu, SensorType.Load, "GPU Core", "D3D 3D");
            _gpuClock = Find(_gpu, SensorType.Clock, "GPU Core");
            _gpuPower = Find(_gpu, SensorType.Power, "GPU Package", "GPU Power", "GPU Board Power", "GPU Core");
            _gpuFan = All(_gpu).FirstOrDefault(s => s.SensorType == SensorType.Fan);
            _vramUsed = Find(_gpu, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used");
            _vramTotal = Find(_gpu, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total");
        }

        // RAM (sanal bellek hariç)
        _ramHw.Clear();
        _ramLoad = _ramUsed = _ramAvail = null;
        foreach (var h in all.Where(h => h.HardwareType == HardwareType.Memory))
        {
            if (h.Name.Contains("Virtual", StringComparison.OrdinalIgnoreCase)) continue;
            var load = Find(h, SensorType.Load, "Memory");
            var used = Find(h, SensorType.Data, "Memory Used");
            var avail = Find(h, SensorType.Data, "Memory Available");
            if (load == null && used == null) continue;
            _ramHw.Add(h);
            _ramLoad ??= load;
            _ramUsed ??= used;
            _ramAvail ??= avail;
        }

        // diskler
        _disks.Clear();
        foreach (var h in all.Where(h => h.HardwareType == HardwareType.Storage).Take(4))
        {
            _disks.Add((h, ShortDiskName(h.Name),
                Find(h, SensorType.Temperature, "Composite Temperature", "Temperature")
                    ?? All(h).FirstOrDefault(s => s.SensorType == SensorType.Temperature),
                Find(h, SensorType.Throughput, "Read Rate"),
                Find(h, SensorType.Throughput, "Write Rate"),
                Find(h, SensorType.Load, "Total Activity"),
                Find(h, SensorType.Load, "Used Space")));
        }

        // ağ
        _nics.Clear();
        foreach (var h in all.Where(h => h.HardwareType == HardwareType.Network))
            _nics.Add((h, Find(h, SensorType.Throughput, "Download Speed"), Find(h, SensorType.Throughput, "Upload Speed")));
    }

    private Snapshot Read()
    {
        var s = new Snapshot { Ready = true };

        if (_cpu != null)
        {
            s.CpuName = _cpuName;
            s.CpuTemp = V(_cpuTemp);
            s.CpuLoad = V(_cpuLoad);
            s.CpuPower = V(_cpuPower);
            s.CpuClock = V(_cpuClockAvg) ?? Average(_cpuCoreClocks);
        }

        if (_gpu != null)
        {
            s.GpuName = _gpuName;
            s.GpuTemp = V(_gpuTemp);
            s.GpuHotspot = V(_gpuHot);
            s.GpuLoad = V(_gpuLoad);
            s.GpuClock = V(_gpuClock);
            s.GpuPower = V(_gpuPower);
            s.GpuFan = V(_gpuFan);
            s.VramUsed = V(_vramUsed);
            s.VramTotal = V(_vramTotal);
        }

        s.RamLoad = V(_ramLoad);
        s.RamUsed = V(_ramUsed);
        var avail = V(_ramAvail);
        if (s.RamUsed is float u && avail is float a) s.RamTotal = u + a;

        if (_disks.Count > 0)
        {
            var arr = new DiskReading[_disks.Count];
            for (int i = 0; i < arr.Length; i++)
            {
                var d = _disks[i];
                arr[i] = new DiskReading
                {
                    Name = d.name,
                    Temp = V(d.temp),
                    Read = V(d.read),
                    Write = V(d.write),
                    Activity = V(d.act),
                    Used = V(d.used),
                };
            }
            s.Disks = arr;
        }

        if (WantAll && _pc != null) s.All = CollectAll(_pc);
        if (Fps is { Running: true } fps) (s.Fps, s.FrameMs, s.FpsLow) = fps.Read();

        // sanal adaptörler trafiği kopyalayabiliyor; en yoğun olanı göster
        float best = -1;
        foreach (var n in _nics)
        {
            float down = V(n.down) ?? 0, up = V(n.up) ?? 0;
            if (n.down == null && n.up == null) continue;
            if (down + up > best)
            {
                best = down + up;
                s.NetDown = down;
                s.NetUp = up;
            }
        }

        return s;
    }

    private static SensorRow[] CollectAll(Computer pc)
    {
        var list = new List<SensorRow>(256);
        void Add(IHardware hw, string groupName)
        {
            foreach (var x in hw.Sensors)
                list.Add(new SensorRow(groupName, hw.HardwareType, x.SensorType, x.Name, V(x), V2(x.Min), V2(x.Max)));
        }
        foreach (var hw in pc.Hardware)
        {
            // ağ bağdaştırıcılarından sadece trafiği olanları göster
            if (hw.HardwareType == HardwareType.Network &&
                hw.Sensors.All(x => x.SensorType != SensorType.Throughput || (x.Value ?? 0) < 1)) continue;
            Add(hw, hw.Name);
            foreach (var sub in hw.SubHardware) Add(sub, hw.Name + " · " + sub.Name);
        }
        return [.. list];
    }

    private static float? V2(float? v) => v is float x && !float.IsNaN(x) && !float.IsInfinity(x) ? x : null;

    // ---------- yardımcılar ----------

    private static float? V(ISensor? s)
    {
        if (s?.Value is not float v || float.IsNaN(v) || float.IsInfinity(v)) return null;
        return v;
    }

    private static float? Average(ISensor[] sensors)
    {
        float sum = 0;
        int n = 0;
        foreach (var x in sensors)
        {
            if (V(x) is float v && v > 0) { sum += v; n++; }
        }
        return n == 0 ? null : sum / n;
    }

    private static IEnumerable<ISensor> All(IHardware hw)
    {
        foreach (var s in hw.Sensors) yield return s;
        foreach (var sub in hw.SubHardware)
            foreach (var s in sub.Sensors) yield return s;
    }

    private static ISensor? Find(IHardware hw, SensorType type, params string[] names)
    {
        foreach (var name in names)
            foreach (var s in All(hw))
                if (s.SensorType == type && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                    return s;
        return null;
    }

    private static string Strip(string name, params string[] junk)
    {
        foreach (var j in junk) name = name.Replace(j, " ", StringComparison.OrdinalIgnoreCase);
        return string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string ShortCpuName(string n)
    {
        // "AMD Ryzen 7 7800X3D 8-Core Processor" -> "Ryzen 7 7800X3D"
        var parts = n.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !p.EndsWith("-Core", StringComparison.OrdinalIgnoreCase)
                        && !p.EndsWith("GHz", StringComparison.OrdinalIgnoreCase)
                        && p != "@");
        return Strip(string.Join(' ', parts),
            "(R)", "(TM)", "CPU", "Processor", "with Radeon Graphics", "AMD", "Intel", "Core ");
    }

    private static string ShortGpuName(string n) =>
        Strip(n, "NVIDIA", "GeForce", "AMD", "Radeon(TM)", "Intel(R)", "Laptop GPU");

    private static string ShortDiskName(string n)
    {
        n = Strip(n, "with Heatsink", "Samsung", "SSD", "NVMe", "Western Digital", "WDC", "Kingston",
            "Crucial", "Seagate", "SAMSUNG", "Solid State Drive", "PCIe");
        return n.Length > 18 ? n[..18].TrimEnd() : n;
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        if (_thread.IsAlive) _thread.Join(2000);
        try { _pc?.Close(); } catch { }
        _wake.Dispose();
    }
}
