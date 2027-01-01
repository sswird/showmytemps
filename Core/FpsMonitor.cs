using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace ShowMyTemps;

/// FPS of the foreground app, from the "present" events Windows emits for DirectX 9-12 (nothing is injected into the game).
/// Vulkan and OpenGL games do not emit them.
sealed class FpsMonitor
{
    static readonly Guid Dxgi = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), D3D9 = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");

    readonly Dictionary<int, Queue<double>> _presents = [];
    TraceEventSession? _session;
    double _latest;

    public string? Error { get; private set; }

    public void Start()
    {
        if (_session != null) return;
        try
        {
            var session = _session = new TraceEventSession("ShowMyTemps-FPS") { StopOnDispose = true };
            session.EnableProvider(Dxgi, TraceEventLevel.Informational);
            session.EnableProvider(D3D9, TraceEventLevel.Informational);
            session.Source.AllEvents += OnEvent;
            new Thread(() => { try { session.Source.Process(); } catch (Exception ex) { Error = ex.Message; } })
            { IsBackground = true, Name = "fps", Priority = ThreadPriority.BelowNormal }.Start();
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
        try { _session?.Dispose(); } catch { }
        _session = null;
        lock (_presents) _presents.Clear();
    }

    void OnEvent(TraceEvent e)
    {
        int id = (int)e.ID;
        if (!(e.ProviderGuid == Dxgi ? id is 42 or 55 : e.ProviderGuid == D3D9 && id == 1)) return;
        double t = e.TimeStampRelativeMSec;
        lock (_presents)
        {
            _latest = Math.Max(_latest, t);
            if (!_presents.TryGetValue(e.ProcessID, out var q)) _presents[e.ProcessID] = q = new(1024);
            q.Enqueue(t);
            while (t - q.Peek() > 10_000) q.Dequeue();
        }
    }

    public (float? Fps, float? Ms, float? Low) Read()
    {
        if (_session == null) return default;
        Win32.GetWindowThreadProcessId(Win32.GetForegroundWindow(), out int pid);
        if (pid == Environment.ProcessId) return default;
        lock (_presents)
        {
            foreach (var dead in _presents.Where(p => _latest - p.Value.Last() > 10_000).Select(p => p.Key).ToList()) _presents.Remove(dead);
            // events arrive up to a second late; two silent seconds mean the app is not drawing
            if (!_presents.TryGetValue(pid, out var q) || _latest - q.Last() > 2000) return default;
            return Compute([.. q]);
        }
    }

    /// times: present timestamps in ms over the last 10 s. FPS covers the last second; the low is the average of the slowest 1% of all frames.
    public static (float? Fps, float? Ms, float? Low) Compute(double[] times)
    {
        int from = Array.FindIndex(times, t => times[^1] - t <= 1000), frames = times.Length - 1 - from;
        double span = frames > 0 ? times[^1] - times[from] : 0;
        if (span <= 0) return default;
        float? low = null;
        if (times.Length >= 60)
        {
            var gaps = times.Zip(times.Skip(1), (a, b) => b - a).OrderDescending().ToArray();
            low = (float)(1000 / gaps.Take(Math.Max(1, gaps.Length / 100)).Average());
        }
        return ((float)(frames * 1000 / span), (float)(span / frames), low);
    }
}
