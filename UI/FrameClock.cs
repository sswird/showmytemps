using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ShowMyTemps.UI;

/// Ekran yenilemesine bağlı kare saati.
/// WinForms zamanlayıcısı 15,6 ms adımlarla ve titrek çalışır; 60 Hz'de bile kareler atlanır,
/// 144 Hz ekranda animasyon takılıyormuş gibi görünür. Bunun yerine bir arka plan iş parçacığı
/// ekran kartının dikey taramasını (vblank) bekler ve UI iş parçacığına "yeni kare" der.
/// Böylece animasyonlar ekran kaç Hz ise o hızda, tam kare sınırında ilerler.
/// Abonesi yokken iş parçacığı uyur; boşta hiç CPU harcamaz.
internal static class FrameClock
{
    [StructLayout(LayoutKind.Sequential)]
    private struct OpenAdapterFromHdc { public IntPtr hDc; public uint hAdapter; public uint LuidLow; public int LuidHigh; public uint VidPnSourceId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaitForVblank { public uint hAdapter; public uint hDevice; public uint VidPnSourceId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CloseAdapter { public uint hAdapter; }

    [DllImport("gdi32.dll")] private static extern int D3DKMTOpenAdapterFromHdc(ref OpenAdapterFromHdc p);
    [DllImport("gdi32.dll")] private static extern int D3DKMTWaitForVerticalBlankEvent(ref WaitForVblank p);
    [DllImport("gdi32.dll")] private static extern int D3DKMTCloseAdapter(ref CloseAdapter p);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint p);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint p);

    private static readonly List<Action> Subs = [];
    private static readonly AutoResetEvent Wake = new(false);
    private static readonly SendOrPostCallback Dispatch = _ => OnFrame();
    private static SynchronizationContext? _ui;
    private static Thread? _thread;
    private static volatile bool _active;
    private static int _queued;
    private static uint _adapter, _source;
    private static long _retryAt;
    private const double MinFrameMs = 5.5;

    /// Her ekran karesinde (UI iş parçacığında) çağrılır.
    public static void Add(Action onFrame)
    {
        if (Subs.Contains(onFrame)) return;
        Subs.Add(onFrame);
        _ui ??= SynchronizationContext.Current;
        if (_ui == null) return;
        _active = true;
        if (_thread == null)
        {
            _thread = new Thread(Loop) { IsBackground = true, Name = "FrameClock", Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }
        Wake.Set();
    }

    public static void Remove(Action onFrame)
    {
        Subs.Remove(onFrame);
        if (Subs.Count == 0) _active = false;
    }

    private static void OnFrame()
    {
        Interlocked.Exchange(ref _queued, 0);
        if (Subs.Count == 0) return;
        foreach (var s in Subs.ToArray())
        {
            try { s(); }
            catch { Subs.Remove(s); }
        }
    }

    private static void Loop()
    {
        var sw = Stopwatch.StartNew();
        bool hiRes = false;
        double last = 0;
        while (true)
        {
            if (!_active)
            {
                if (hiRes) { timeEndPeriod(1); hiRes = false; }
                Wake.WaitOne();
                last = sw.Elapsed.TotalMilliseconds;
                continue;
            }
            if (!hiRes) { timeBeginPeriod(1); hiRes = true; }

            // çok yüksek yenileme hızlarında (240-360 Hz) her taramayı çizmeye gerek yok:
            // kareler arası en az ~5,5 ms (165 Hz'e kadar her tarama, 280 Hz'de bir atlayarak 140 kare)
            double now;
            int guard = 0;
            do
            {
                WaitForNextFrame(sw);
                now = sw.Elapsed.TotalMilliseconds;
            } while (now - last < MinFrameMs && ++guard < 8);
            last = now;
            if (Interlocked.Exchange(ref _queued, 1) == 0)
                _ui!.Post(Dispatch, null);
        }
    }

    private static void WaitForNextFrame(Stopwatch sw)
    {
        // 1) ekran kartının dikey taraması (Chromium'un da kullandığı yol)
        if (_adapter == 0 && sw.ElapsedMilliseconds >= _retryAt) OpenAdapter(sw);
        if (_adapter != 0)
        {
            var w = new WaitForVblank { hAdapter = _adapter, VidPnSourceId = _source };
            try
            {
                if (D3DKMTWaitForVerticalBlankEvent(ref w) == 0) return;
            }
            catch { }
            CloseCurrent();
            _retryAt = sw.ElapsedMilliseconds + 2000; // ekran değişmiş olabilir; biraz sonra yeniden dene
        }
        // 2) DWM'in bir sonraki kareyi göstermesi
        try
        {
            if (DwmFlush() == 0) return;
        }
        catch { }
        // 3) son çare
        Thread.Sleep(15);
    }

    private static void OpenAdapter(Stopwatch sw)
    {
        IntPtr dc = Native.GetDC(IntPtr.Zero);
        try
        {
            var o = new OpenAdapterFromHdc { hDc = dc };
            if (D3DKMTOpenAdapterFromHdc(ref o) == 0)
            {
                _adapter = o.hAdapter;
                _source = o.VidPnSourceId;
            }
            else _retryAt = sw.ElapsedMilliseconds + 5000;
        }
        catch { _retryAt = long.MaxValue; }
        finally { Native.ReleaseDC(IntPtr.Zero, dc); }
    }

    private static void CloseCurrent()
    {
        if (_adapter == 0) return;
        var c = new CloseAdapter { hAdapter = _adapter };
        try { D3DKMTCloseAdapter(ref c); } catch { }
        _adapter = 0;
    }
}
