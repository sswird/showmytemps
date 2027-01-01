using System.Diagnostics;
using LibreHardwareMonitor.Hardware;

namespace ShowMyTemps;

/// Reads the hardware on its own thread and hands out one Reading per round.
sealed class SensorHub : IDisposable
{
    public event Action<Reading>? Updated;

    public volatile int IntervalMs = 1000;
    /// Only the hardware someone is looking at is queried.
    public volatile HashSet<string> Groups = [];
    /// Everything, including motherboard, fans and voltages (Sensors page).
    public volatile bool Everything;
    public readonly FpsMonitor Fps = new();

    readonly AutoResetEvent _wake = new(false);
    readonly Thread _thread;
    volatile bool _stop;

    public SensorHub() => _thread = new Thread(Run) { IsBackground = true, Name = "sensors", Priority = ThreadPriority.BelowNormal };
    public void Start() => _thread.Start();
    public void Poke() => _wake.Set();

    void Run()
    {
        var pc = new Computer
        {
            IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true, IsStorageEnabled = true,
            IsNetworkEnabled = true, IsMotherboardEnabled = true, IsControllerEnabled = true,
        };
        try
        {
            pc.Open();
            foreach (var hw in pc.Hardware) Update(hw); // some AMD sensors only appear after the first update
        }
        catch (Exception ex)
        {
            Updated?.Invoke(new Reading { Error = ex.Message });
            return;
        }

        var sw = new Stopwatch();
        long lastDisk = 0;
        while (!_stop)
        {
            sw.Restart();
            Reading r;
            try
            {
                // disks are slow to ask, never more than once a second
                bool disks = Environment.TickCount64 - lastDisk >= 950;
                if (disks) lastDisk = Environment.TickCount64;
                r = Read([.. pc.Hardware], disks);
            }
            catch (Exception ex) { r = new Reading { Error = ex.Message }; }
            if (!_stop) Updated?.Invoke(r);
            _wake.WaitOne((int)Math.Max(100, IntervalMs - sw.ElapsedMilliseconds));
        }
        try { pc.Close(); } catch { }
    }

    static void Update(IHardware hw)
    {
        // one failing device must not stop the others
        try
        {
            hw.Update();
            foreach (var sub in hw.SubHardware) sub.Update();
        }
        catch { }
    }

    static string GroupOf(IHardware h) => h.HardwareType switch
    {
        HardwareType.Cpu => "cpu",
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => "gpu",
        HardwareType.Memory => "ram",
        HardwareType.Storage => "disk",
        HardwareType.Network => "net",
        _ => "",
    };

    Reading Read(IHardware[] all, bool disks)
    {
        var groups = Groups;
        foreach (var h in all)
        {
            string g = GroupOf(h);
            if ((Everything || groups.Contains(g)) && (g != "disk" || disks)) Update(h);
        }

        var r = new Reading();
        void Put(string id, float? v)
        {
            // the library reports 0 when Windows blocks its driver; a missing value is honest, "0°C" is not
            if (v is float x && (x > 0 || id is not ("cpu.temp" or "cpu.clock" or "cpu.power"))) r.Values[id] = x;
        }
        static float? Sum(IEnumerable<float?> xs) => xs.Where(x => x != null).DefaultIfEmpty(null).Aggregate((a, b) => a + b);

        if (all.FirstOrDefault(h => GroupOf(h) == "cpu") is { } cpu)
        {
            r.CpuName = CpuName(cpu.Name);
            Put("cpu.temp", Find(cpu, SensorType.Temperature, "Core (Tctl/Tdie)", "CPU Package", "Core (Tctl)", "Core Max", "Core Average", "CPU Cores")
                ?? Sensors(cpu).Where(s => s.SensorType == SensorType.Temperature && !s.Name.Contains("Distance")).Select(Value).FirstOrDefault(v => v != null));
            Put("cpu.load", Find(cpu, SensorType.Load, "CPU Total"));
            Put("cpu.power", Find(cpu, SensorType.Power, "Package", "CPU Package", "CPU Cores"));
            Put("cpu.clock", Find(cpu, SensorType.Clock, "Cores (Average)")
                ?? Sensors(cpu).Where(s => s.SensorType == SensorType.Clock && s.Name.StartsWith("Core #") && !s.Name.Contains("Effective"))
                    .Select(Value).Where(v => v > 0).Average());
        }

        // dedicated card first; of two alike, the one with more memory
        var gpu = all.Where(h => GroupOf(h) == "gpu")
            .OrderByDescending(h => h.HardwareType switch { HardwareType.GpuNvidia => 3, HardwareType.GpuAmd => 2, _ => 1 })
            .ThenByDescending(h => VramTotal(h) ?? 0).FirstOrDefault();
        if (gpu != null)
        {
            r.GpuName = Strip(gpu.Name, "NVIDIA", "GeForce", "AMD", "Radeon(TM)", "Intel(R)", "Laptop GPU");
            Put("gpu.temp", Find(gpu, SensorType.Temperature, "GPU Core"));
            Put("gpu.hotspot", Find(gpu, SensorType.Temperature, "GPU Hot Spot"));
            Put("gpu.load", Find(gpu, SensorType.Load, "GPU Core", "D3D 3D"));
            Put("gpu.clock", Find(gpu, SensorType.Clock, "GPU Core"));
            Put("gpu.power", Find(gpu, SensorType.Power, "GPU Package", "GPU Power", "GPU Board Power", "GPU Core"));
            Put("gpu.fan", Sensors(gpu).Where(s => s.SensorType == SensorType.Fan).Select(Value).FirstOrDefault());
            Put("gpu.vram", Find(gpu, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used") / 1024);
            r.VramTotal = (VramTotal(gpu) ?? 0) / 1024;
        }

        foreach (var h in all.Where(h => GroupOf(h) == "ram" && !h.Name.Contains("Virtual")))
        {
            if (Find(h, SensorType.Data, "Memory Used") is not float used) continue;
            Put("ram.used", used);
            Put("ram.load", Find(h, SensorType.Load, "Memory"));
            r.RamTotal = used + (Find(h, SensorType.Data, "Memory Available") ?? 0);
            break;
        }

        var drives = all.Where(h => GroupOf(h) == "disk").ToArray();
        Put("disk.temp", drives.Select(h => Find(h, SensorType.Temperature, "Composite Temperature", "Temperature")
            ?? Sensors(h).Where(s => s.SensorType == SensorType.Temperature).Select(Value).FirstOrDefault()).Max());
        Put("disk.read", Sum(drives.Select(h => Find(h, SensorType.Throughput, "Read Rate"))));
        Put("disk.write", Sum(drives.Select(h => Find(h, SensorType.Throughput, "Write Rate"))));

        // virtual adapters mirror the real one's traffic: take the busiest instead of adding them up
        var nic = all.Where(h => GroupOf(h) == "net")
            .Select(h => (Down: Find(h, SensorType.Throughput, "Download Speed") ?? 0, Up: Find(h, SensorType.Throughput, "Upload Speed") ?? 0))
            .OrderByDescending(n => n.Down + n.Up).Take(1).ToArray();
        if (nic.Length > 0) { Put("net.down", nic[0].Down); Put("net.up", nic[0].Up); }

        if (Fps.Read() is var (fps, ms, low)) { Put("fps", fps); Put("frametime", ms); Put("fps.low", low); }
        Put("sys.time", (float)DateTime.Now.TimeOfDay.TotalMinutes);

        if (Everything)
            foreach (var h in all)
                foreach (var s in Sensors(h))
                    r.All.Add(new(h.Name, s.Name, s.SensorType.ToString(), Value(s), Clean(s.Min), Clean(s.Max)));
        return r;
    }

    static float? VramTotal(IHardware h) => Find(h, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total");

    static float? Clean(float? v) => v is float x && float.IsFinite(x) ? x : null;
    static float? Value(ISensor s) => Clean(s.Value);
    static IEnumerable<ISensor> Sensors(IHardware h) => h.Sensors.Concat(h.SubHardware.SelectMany(x => x.Sensors));

    /// First of the names (in order of preference) that has a value.
    static float? Find(IHardware h, SensorType type, params string[] names)
    {
        foreach (var n in names)
            foreach (var s in Sensors(h))
                if (s.SensorType == type && s.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && Value(s) is float v) return v;
        return null;
    }

    static string Strip(string name, params string[] junk)
    {
        foreach (var j in junk) name = name.Replace(j, " ", StringComparison.OrdinalIgnoreCase);
        return string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// "AMD Ryzen 7 7800X3D 8-Core Processor" -> "Ryzen 7 7800X3D"
    public static string CpuName(string n) => Strip(
        string.Join(' ', n.Split(' ').Where(p => !p.EndsWith("-Core") && !p.EndsWith("GHz") && p != "@")),
        "(R)", "(TM)", "CPU", "Processor", "with Radeon Graphics", "AMD", "Intel", "Core ");

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        if (_thread.IsAlive) _thread.Join(2000);
        Fps.Stop();
    }
}
