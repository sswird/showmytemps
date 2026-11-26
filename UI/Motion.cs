using System.Diagnostics;

namespace ShowMyTemps.UI;

/// Hafif animasyon motoru. Kareler FrameClock'tan gelir (ekran yenilemesiyle aynı anda);
/// hareket eden bir şey yoksa saate abonelik biter, boşta hiç CPU harcamaz.
internal static class Motion
{
    /// Ayarlardan animasyonlar kapatılınca tüm geçişler anında biter.
    public static bool Enabled { get; set; } = true;

    /// Süre çarpanı: 0,65 hızlı, 1 normal, 1,5 yavaş.
    public static float Speed { get; set; } = 1f;

    private static readonly List<Tween> Active = [];
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly Action FrameHandler = Tick;
    private static bool _subscribed;

    internal static double NowMs => Clock.Elapsed.TotalMilliseconds;

    internal static void Add(Tween t)
    {
        if (!Active.Contains(t)) Active.Add(t);
        if (!_subscribed)
        {
            _subscribed = true;
            FrameClock.Add(FrameHandler);
        }
    }

    internal static void Remove(Tween t) => Active.Remove(t);

    private static void Tick()
    {
        double now = NowMs;
        for (int i = Active.Count - 1; i >= 0; i--)
        {
            if (i >= Active.Count) continue;
            var t = Active[i];
            bool running;
            try { running = t.Step(now); }
            catch { running = false; }
            if (!running)
            {
                Active.Remove(t);
                t.Finish();
            }
        }
        if (Active.Count == 0 && _subscribed)
        {
            _subscribed = false;
            FrameClock.Remove(FrameHandler);
        }
    }

    public static float EaseOut(float t) => 1 - MathF.Pow(1 - t, 3);

    /// Doğal yavaşlayan eğri (cubic-bezier 0.2, 0, 0, 1): yumuşak kalkar, sonda süzülmeden oturur.
    /// Büyük hareketlerde (sayfa geçişi, açılıp kapanma, gösterge kayması) kullanılır.
    public static float Standard(float t)
    {
        t = Math.Clamp(t, 0, 1) * (StandardLut.Length - 1);
        int i = (int)t;
        if (i >= StandardLut.Length - 1) return 1;
        return StandardLut[i] + (StandardLut[i + 1] - StandardLut[i]) * (t - i);
    }

    private static readonly float[] StandardLut = BezierLut(0.2f, 0f, 0f, 1f);

    private static float[] BezierLut(float x1, float y1, float x2, float y2)
    {
        static float B(float u, float p1, float p2)
        {
            float v = 1 - u;
            return 3 * v * v * u * p1 + 3 * v * u * u * p2 + u * u * u;
        }
        const int n = 128;
        var lut = new float[n + 1];
        for (int i = 0; i <= n; i++)
        {
            float x = i / (float)n, lo = 0, hi = 1, u = x;
            for (int it = 0; it < 24; it++)
            {
                u = (lo + hi) / 2;
                if (B(u, x1, x2) < x) lo = u; else hi = u;
            }
            lut[i] = B(u, y1, y2);
        }
        lut[n] = 1;
        return lut;
    }

    /// Daha yumuşak duruş (quint): uzun geçişlerde "süzülme" hissi verir.
    public static float EaseOutQuint(float t) => 1 - MathF.Pow(1 - t, 5);

    public static float EaseInOut(float t) =>
        t < 0.5f ? 4 * t * t * t : 1 - MathF.Pow(-2 * t + 2, 3) / 2;

    /// Hafif taşan yay: sona doğru hedefi biraz geçip geri oturur.
    public static float EaseOutBack(float t)
    {
        const float c1 = 1.4f, c3 = c1 + 1;
        return 1 + c3 * MathF.Pow(t - 1, 3) + c1 * MathF.Pow(t - 1, 2);
    }
}

/// Bir sayıyı hedefe yumuşakça taşır; her karede verilen geri çağrıyı (genelde Invalidate) çalıştırır.
internal sealed class Tween
{
    private float _from, _to;
    private double _start;
    private double _duration;
    private Action? _done;
    private readonly Action _changed;
    private readonly Func<float, float> _ease;

    public float Value { get; private set; }
    public float Target => _to;
    public bool Running { get; private set; }

    public Tween(float initial, Action changed, Func<float, float>? ease = null)
    {
        Value = _to = initial;
        _changed = changed;
        _ease = ease ?? Motion.EaseOut;
    }

    public void To(float target, int ms = 160, Action? done = null)
    {
        if (Math.Abs(target - _to) < 0.0001f && Math.Abs(target - Value) < 0.0001f)
        {
            done?.Invoke();
            return;
        }
        _to = target;
        _done = done;
        if (!Motion.Enabled || ms <= 0)
        {
            Snap(target);
            return;
        }
        _from = Value;
        _start = Motion.NowMs;
        _duration = ms * Motion.Speed;
        Running = true;
        Motion.Add(this);
    }

    public void Snap(float v)
    {
        Motion.Remove(this);
        Running = false;
        Value = _to = v;
        _changed();
        Finish();
    }

    internal bool Step(double now)
    {
        float t = (float)Math.Clamp((now - _start) / Math.Max(1, _duration), 0, 1);
        Value = _from + (_to - _from) * _ease(t);
        if (t >= 1) Running = false;
        _changed();
        return t < 1;
    }

    internal void Finish()
    {
        var d = _done;
        _done = null;
        d?.Invoke();
    }
}
