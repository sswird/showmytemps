using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ShowMyTemps;

/// Just enough of Event Tracing for Windows to follow a few providers live.
/// The structures are large and mostly unused, so fields are written at their x64 offsets (evntrace.h, evntcons.h).
static class Etw
{
    public delegate void Event(Guid provider, int id, int pid, double ms);
    delegate void RecordCallback(nint record);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int StartTrace(out long session, string name, nint props);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int ControlTrace(long session, string? name, nint props, int code);
    [DllImport("advapi32.dll")] static extern int EnableTraceEx2(long session, in Guid provider, int code, byte level, long any, long all, int timeout, nint extra);
    [DllImport("advapi32.dll", EntryPoint = "OpenTraceW", SetLastError = true)] static extern long OpenTrace(nint logfile);
    [DllImport("advapi32.dll")] static extern int ProcessTrace(in long trace, int count, nint start, nint end);
    [DllImport("advapi32.dll")] static extern int CloseTrace(long trace);

    const int PropsSize = 120, NameSpace = 512, AlreadyExists = 183;

    static T WithProps<T>(Func<nint, T> use)
    {
        nint p = Marshal.AllocHGlobal(PropsSize + NameSpace);
        try
        {
            Marshal.Copy(new byte[PropsSize + NameSpace], 0, p, PropsSize + NameSpace);
            Marshal.WriteInt32(p, 0, PropsSize + NameSpace);
            Marshal.WriteInt32(p, 40, 1);         // ClientContext: precise clock
            Marshal.WriteInt32(p, 44, 0x20000);   // WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 64);        // buffer size, KB
            Marshal.WriteInt32(p, 64, 0x100);     // EVENT_TRACE_REAL_TIME_MODE
            Marshal.WriteInt32(p, 68, 1);         // hand over events every second
            Marshal.WriteInt32(p, 116, PropsSize); // where Windows writes the session name
            return use(p);
        }
        finally { Marshal.FreeHGlobal(p); }
    }

    public static void Start(string name, params Guid[] providers)
    {
        var (error, session) = WithProps(p => (StartTrace(out long s, name, p), s));
        if (error == AlreadyExists) // sessions outlive a crashed app
        {
            Stop(name);
            (error, session) = WithProps(p => (StartTrace(out long s, name, p), s));
        }
        if (error != 0) throw new Win32Exception(error);
        foreach (var g in providers)
            if (EnableTraceEx2(session, g, 1, 4, 0, 0, 0, 0) is not 0 and var e)
            {
                Stop(name);
                throw new Win32Exception(e);
            }
    }

    public static void Stop(string name) => WithProps(p => ControlTrace(0, name, p, 1));

    /// Blocks until the session stops (or the file ends), calling back for every event.
    public static void Listen(string source, bool file, Event on)
    {
        RecordCallback callback = r => on(Marshal.PtrToStructure<Guid>(r + 24), (ushort)Marshal.ReadInt16(r, 40), Marshal.ReadInt32(r, 12), Marshal.ReadInt64(r, 16) / 10_000.0);
        nint log = Marshal.AllocHGlobal(448), text = Marshal.StringToHGlobalUni(source);
        try
        {
            Marshal.Copy(new byte[448], 0, log, 448);
            Marshal.WriteIntPtr(log, file ? 0 : 8, text);
            Marshal.WriteInt32(log, 28, 0x10000000 | (file ? 0 : 0x100)); // event records, live
            Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(callback));
            long trace = OpenTrace(log);
            if (trace == -1) throw new Win32Exception();
            int error = ProcessTrace(trace, 1, 0, 0);
            CloseTrace(trace);
            if (error != 0) throw new Win32Exception(error);
        }
        finally
        {
            Marshal.FreeHGlobal(log);
            Marshal.FreeHGlobal(text);
            GC.KeepAlive(callback);
        }
    }
}
