namespace ShowMyTemps;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var single = new Mutex(true, @"Local\ShowMyTemps.Overlay", out bool first);
        if (!first)
        {
            // zaten çalışıyor: o kopyanın penceresini aç
            try
            {
                using var ev = EventWaitHandle.OpenExisting(App.ShowEventName);
                ev.Set();
            }
            catch { }
            return;
        }

        // hiçbir hata uygulamayı sessizce kapatmasın: kaydet ve göster
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Crash.Report(e.Exception, fatal: false);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Crash.Report(e.ExceptionObject as Exception, fatal: true);

        Native.MakeProcessQuiet();
        ApplicationConfiguration.Initialize();
        EmbeddedFonts.Load();
        // menüler, ipuçları ve tüm WinForms kontrolleri varsayılan olarak Google Sans kullansın
        try { Application.SetDefaultFont(UI.Ui.Font(9f)); } catch { }
        try
        {
            Application.Run(new App(Settings.Load()));
        }
        catch (Exception ex)
        {
            Crash.Report(ex, fatal: true);
        }
    }
}

internal static class Crash
{
    public static readonly string LogPath = Path.Combine(Settings.Dir, "crash.log");
    private static bool _shown;

    public static void Report(Exception? ex, bool fatal)
    {
        string text = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {(fatal ? "ÖLÜMCÜL" : "hata")}\n{ex}\n\n";
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            File.AppendAllText(LogPath, text);
        }
        catch { }

        if (_shown) return; // aynı anda üst üste pencere açma
        _shown = true;
        try
        {
            MessageBox.Show(
                (fatal ? "ShowMyTemps beklenmedik bir hatayla karşılaştı ve kapanacak.\n\n"
                       : "ShowMyTemps bir hatayla karşılaştı, çalışmaya devam ediyor.\n\n") +
                (ex?.Message ?? "Bilinmeyen hata") + $"\n\nAyrıntılar: {LogPath}",
                "ShowMyTemps", MessageBoxButtons.OK, fatal ? MessageBoxIcon.Error : MessageBoxIcon.Warning);
        }
        catch { }
        _shown = false;
    }
}
