using System.Runtime.InteropServices;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace ShowMyTemps;

/// Ön plandaki uygulamanın FPS'ini Windows olay izleme (ETW) ile ölçer: DirectX 9–12'nin her
/// "Present" çağrısı bir olay üretir, son bir saniyedeki olaylar sayılır. Oyuna hiçbir şey enjekte edilmez.
/// Yönetici izni gerekir (uygulama zaten yönetici olarak çalışıyor). Vulkan/OpenGL oyunlarında değer çıkmaz.
internal sealed class FpsMonitor : IDisposable
{
    private static readonly Guid DxgiProvider = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    private static readonly Guid D3D9Provider = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");
    private const int DxgiPresentStart = 42, DxgiPresentMpoStart = 55, D3D9PresentStart = 1;

    private readonly object _lock = new();
    private readonly Dictionary<int, Queue<double>> _presents = [];
    private TraceEventSession? _session;
    private Thread? _thread;
    private double _latest;

    public bool Running => _session != null;
    public string? Error { get; private set; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    public void Start()
    {
        if (_session != null) return;
        try
        {
            if (TraceEventSession.IsElevated() != true)
            {
                Error = "Yönetici izni gerekiyor";
                return;
            }
            var session = new TraceEventSession("ShowMyTemps-FPS") { StopOnDispose = true };
            session.EnableProvider(DxgiProvider, TraceEventLevel.Informational);
            session.EnableProvider(D3D9Provider, TraceEventLevel.Informational);
            session.Source.AllEvents += OnEvent;
            _session = session;
            _thread = new Thread(() =>
            {
                try { session.Source.Process(); }
                catch (Exception ex) { Error = ex.Message; }
            }) { IsBackground = true, Name = "fps-etw", Priority = ThreadPriority.BelowNormal };
            _thread.Start();
            Error = null;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Stop();
        }
    }

    public void Stop()
    {
        var s = _session;
        _session = null;
        try { s?.Dispose(); } catch { }
        lock (_lock) _presents.Clear();
    }

    private void OnEvent(TraceEvent e)
    {
        int id = (int)e.ID;
        bool present = e.ProviderGuid == DxgiProvider ? id is DxgiPresentStart or DxgiPresentMpoStart
                     : e.ProviderGuid == D3D9Provider && id == D3D9PresentStart;
        if (!present) return;
        double t = e.TimeStampRelativeMSec;
        lock (_lock)
        {
            if (!_presents.TryGetValue(e.ProcessID, out var q)) _presents[e.ProcessID] = q = new Queue<double>(256);
            q.Enqueue(t);
            while (q.Count > 0 && t - q.Peek() > 10000) q.Dequeue(); // 1% düşük için son 10 sn
            if (t > _latest) _latest = t;
        }
    }

    /// Ön plandaki uygulamanın FPS'i ve ortalama kare süresi (ms). Veri yoksa null.
    public (float? fps, float? frameMs, float? low) Read()
    {
        if (_session == null) return (null, null, null);
        var fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return (null, null, null);
        GetWindowThreadProcessId(fg, out uint pid);
        if (pid == Environment.ProcessId) return (null, null, null);

        lock (_lock)
        {
            // eski süreçlerin kuyruklarını ara sıra temizle
            if (_presents.Count > 64)
                foreach (var key in _presents.Where(kv => kv.Value.Count == 0 || _latest - kv.Value.Last() > 5000).Select(kv => kv.Key).ToList())
                    _presents.Remove(key);

            if (!_presents.TryGetValue((int)pid, out var q) || q.Count < 2) return (null, null, null);
            var arr = q.ToArray();
            double last = arr[^1];
            // ETW olayları ~1 sn gecikmeyle gelir; uygulama 2 sn'dir çizim yapmıyorsa değer yok say
            if (_latest - last > 2000) return (null, null, null);
            // FPS: son 1 saniye
            int firstRecent = Array.FindIndex(arr, x => last - x <= 1000);
            int recent = arr.Length - firstRecent;
            if (recent < 2) return (null, null, null);
            double span = last - arr[firstRecent];
            if (span <= 0) return (null, null, null);
            float frameMs = (float)(span / (recent - 1));
            float fps = 1000f / frameMs;
            // 1% düşük: son 10 saniyedeki en yavaş %1 karenin ortalaması
            float? low = null;
            if (arr.Length >= 60)
            {
                var gaps = new double[arr.Length - 1];
                for (int i = 1; i < arr.Length; i++) gaps[i - 1] = arr[i] - arr[i - 1];
                Array.Sort(gaps);
                int n = Math.Max(1, gaps.Length / 100);
                double sum = 0;
                for (int i = gaps.Length - n; i < gaps.Length; i++) sum += gaps[i];
                if (sum > 0) low = (float)(1000.0 / (sum / n));
            }
            return (fps, frameMs, low);
        }
    }

    public void Dispose() => Stop();
}
