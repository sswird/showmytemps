using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ShowMyTemps;

/// Checks the logic that is easy to get wrong; "sensors" prints a real reading, a folder argument saves pictures of every design and page.
static class Check
{
    static void Is<T>(T got, T want, string what)
    {
        if (!Equals(got, want)) throw new Exception($"{what}: expected {want}, got {got}");
    }

    static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;

    static Metric M(string id) => Metrics.All.First(m => m.Id == id);

    [STAThread]
    static void Main(string[] args)
    {
        string F(string id, float? v, bool f = false) { var (n, u) = Metrics.Format(M(id), v, f); return n + u; }
        Is(F("cpu.temp", 64.4f), "64°C", "celsius");
        Is(F("cpu.temp", 100, true), "212°F", "fahrenheit");
        Is(F("cpu.clock", 4850), "4.85 GHz", "clock");
        Is(F("net.down", 142_000), "139 KB/s", "KB rate");
        Is(F("net.down", 1_850_000), "1.8 MB/s", "MB rate");
        Is(F("net.down", 999.6f * 1024), "1.0 MB/s", "rate near the unit change");
        Is(F("sys.time", 65), "01:05", "time");
        Is(F("fps", null), "–", "missing value");

        // 10 s at 100 FPS, with a single 50 ms hitch
        var times = Enumerable.Range(0, 1000).Select(i => i * 10.0 + (i >= 500 ? 40 : 0)).ToArray();
        var (fps, ms, low) = FpsMonitor.Compute(times);
        Is(MathF.Round(fps!.Value), 100f, "fps");
        Is(MathF.Round(ms!.Value, 1), 10f, "frame time");
        Is(low < 75, true, "1% low notices the hitch");
        Is(FpsMonitor.Compute([5.0]).Fps, null, "one frame is not a rate");

        Is(SensorHub.CpuName("AMD Ryzen 7 7800X3D 8-Core Processor"), "Ryzen 7 7800X3D", "cpu name");

        var s = new Settings();
        Is((s.Heat(M("cpu.temp"), 79), s.Heat(M("cpu.temp"), 80), s.Heat(M("cpu.temp"), 90)), (0, 1, 2), "heat limits");
        Is(s.Heat(M("gpu.hotspot"), 88), 0, "hot spot runs hotter");

        Is(OverlayWindow.Position(0, 0, 1920, 1080, 200, 100, s), (12, 12), "top left");
        (s.AnchorRight, s.AnchorBottom) = (true, true);
        Is(OverlayWindow.Position(-1920, 0, 0, 1080, 200, 100, s), (-212, 968), "bottom right of a left-hand monitor");
        s.OffsetX = 5000;
        Is(OverlayWindow.Position(0, 0, 1920, 1080, 200, 100, s).X, 0, "stays on the monitor");

        var v1 = Settings.ImportV1("""{"Language":"tr","Layout":17,"Scale":90,"Accent":"heat","CpuWarn":95,"CpuHot":90,"Items":[{"Id":"fps","On":true},{"Id":"cpu.temp","On":false},{"Id":"old.thing","On":true}]}""");
        Is((v1.Language, v1.Scale, v1.Look.HeatColors, string.Join(",", v1.Items)), ("tr", 90, true, "fps"), "v1 import");

        var v20 = Settings.Parse("""{"Design":7,"Opacity":50,"Radius":20,"HeatColors":true,"Accent":"#4FA8E8","LightOverlay":false,"Items":["fps"]}""");
        Is((v20.Look.Opacity, v20.Look.Radius, v20.Look.HeatColors, v20.Look.Accent, v20.Looks.Count), (50, 20, true, "#4FA8E8", 1), "the one shared look of 2.1 goes to its design");
        v20.Design = 3;
        Is(v20.Look.Opacity, null, "and not to the others");

        var own = Settings.Parse("""{"Order":["net.up","gpu.load","nonsense","gpu.load"],"Looks":{"0":{"Text":"#12","Parts":{"cpu":"#FF0000"},"Opacity":400},"5":null}}""");
        Is(string.Join(",", own.Ordered().Select(g => g.Key)), "net,gpu,fps,cpu,ram,disk,sys", "own group order, new groups at the end");
        Is(string.Join(",", own.Ordered().First(g => g.Key == "gpu").Take(2).Select(m => m.Id)), "gpu.load,gpu.temp", "own value order");
        Is((own.Order.Count, own.LookOf(0).Opacity, own.LookOf(5).Text), (Metrics.All.Length, 100, ""), "broken entries are repaired");
        var panel = OverlayView.Designs[0];
        Is(OverlayView.ColorOf(own.LookOf(0), panel, "text"), OverlayView.ColorOf(new(), panel, "text"), "half-typed color is ignored");
        Is(OverlayView.ColorOf(own.LookOf(0), panel, "cpu"), Colors.Red, "own color for one part");
        Is(v1.Limits["cpu"][1], 90, "nonsense limits are replaced");

        Is(OverlayView.Order.Order().SequenceEqual(Enumerable.Range(0, OverlayView.Designs.Length)), true, "gallery lists every design once");

        // dragging: a short row above a tall one, and chips that wrap onto a second line
        List<Rect> column = [new(0, 0, 300, 40), new(0, 40, 300, 100)];
        Is((MainWindow.DropIndex(column, 0, new(9, 60)), MainWindow.DropIndex(column, 0, new(9, 100))), (0, 1), "only past the middle");
        Is(MainWindow.DropIndex([column[1] with { Y = 0 }, column[0] with { Y = 100 }], 1, new(9, 100)), 1, "and it stays there");
        List<Rect> wrapped = [new(0, 0, 80, 30), new(80, 0, 50, 30), new(0, 30, 60, 30), new(60, 30, 60, 30)];
        Is((MainWindow.DropIndex(wrapped, 0, new(120, 9)), MainWindow.DropIndex(wrapped, 0, new(70, 40)), MainWindow.DropIndex(wrapped, 3, new(500, 9))), (1, 3, 3), "chips across lines");

        // every design has to cope with any mix of values, including none
        var every = Metrics.All.Select(m => m.Id).ToHashSet();
        var mixes = new[] { new Settings().Items, every, [], ["net.up"], ["ram.load", "gpu.vram"] };
        var extreme = new Reading { VramTotal = 1, RamTotal = 1, Values = Metrics.All.ToDictionary(m => m.Id, m => m.Kind == Kind.Time ? 1439 : 123_456f) };
        var zero = new Reading { Values = Metrics.All.ToDictionary(m => m.Id, _ => 0f) };
        foreach (var items in mixes)
            foreach (var r in new[] { OverlayView.Sample, extreme, zero, new Reading() })
                for (int d = 0; d < OverlayView.Designs.Length; d++)
                {
                    var v = new OverlayView();
                    v.Show(new Settings { Items = items }, r, OverlayView.SampleHistory, d);
                    Render(v, null);
                    v.Show(new Settings { Items = items, DeviceNames = true, Names = { ["ram"] = "a very long name!!" }, Looks = { [d] = new() { Font = "No such font", Back = "x", Parts = { ["cpu"] = "" } } } }, r, OverlayView.SampleHistory, d);
                    Render(v, null);
                }
        var half = OverlayView.Blend(new() { Values = { ["cpu.temp"] = 40, ["sys.time"] = 10 } }, new() { Values = { ["cpu.temp"] = 60, ["sys.time"] = 20, ["fps"] = 90 } }, 0.5f);
        Is((half["cpu.temp"], half["sys.time"], half["fps"]), (50f, 20f, 90f), "glide between readings");
        Console.WriteLine("checks ok");
        if (args is ["sensors"]) Sensors();
        else if (args is ["etl", var file])
        {
            // reading a recorded trace exercises the same structures as live FPS, without administrator rights
            var seen = new List<(Guid, int Id, int Pid, double Ms)>();
            Etw.Listen(file, file: true, (g, id, pid, ms) => seen.Add((g, id, pid, ms)));
            foreach (var x in seen.Take(4).Append(seen[^1])) Console.WriteLine($"{x.Item1} id {x.Id} pid {x.Pid} {DateTime.FromFileTime((long)(x.Ms * 10_000)):u}");
            Console.WriteLine($"{seen.Count} events");
        }
        else if (args.Length > 0) Pictures(args[0], every);
    }

    /// Prints what this computer really reports (CPU temperature and FPS need an administrator prompt).
    static void Sensors()
    {
        using var hub = new SensorHub { Groups = [.. Metrics.Groups], Everything = true, IntervalMs = 500 };
        var got = new System.Collections.Concurrent.BlockingCollection<Reading>();
        hub.Updated += got.Add;
        hub.Fps.Start();
        hub.Start();
        for (int i = 0; i < 3; i++) got.Take();
        var r = got.Take();
        Console.WriteLine($"{r.CpuName} | {r.GpuName} | VRAM {r.VramTotal:0.0} | RAM {r.RamTotal:0.0} | {r.All.Count} sensors | {r.Error}");
        Console.WriteLine($"FPS: {hub.Fps.Error ?? "listening"}");
        foreach (var m in Metrics.All) { var (n, u) = Metrics.Format(m, r[m.Id], false); Console.WriteLine($"{m.Id,-12} {n}{u}"); }
    }

    static Size Render(FrameworkElement v, string? path, Brush? back = null, double scale = 1.25)
    {
        v.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        v.Arrange(new Rect(v.DesiredSize));
        return Save(v, v.DesiredSize, path, back, scale);
    }

    static Size Save(Visual v, Size size, string? path, Brush? back, double scale)
    {
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        if (back != null) { var d = new DrawingVisual(); using (var dc = d.RenderOpen()) dc.DrawRectangle(back, null, new Rect(size)); bmp.Render(d); }
        bmp.Render(v);
        if (path == null) return size;
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(path);
        png.Save(f);
        return size;
    }

    static void Pictures(string dir, HashSet<string> every)
    {
        // the app gets this from its message loop
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        Directory.CreateDirectory(dir);
        foreach (var (name, settings) in new[] { ("default", new Settings()), ("all", new Settings { Items = every }), ("names", new Settings { DeviceNames = true, Names = { ["ram"] = "G.Skill 32 GB" } }) })
        {
            var sheet = new WrapPanel { Width = 1300, Background = new SolidColorBrush(Color.FromRgb(0x5A, 0x60, 0x66)) };
            for (int d = 0; d < OverlayView.Designs.Length; d++)
            {
                var v = new OverlayView { Margin = new(14), VerticalAlignment = VerticalAlignment.Top };
                v.Show(settings, OverlayView.Sample, OverlayView.SampleHistory, d);
                sheet.Children.Add(v);
            }
            Render(sheet, Path.Combine(dir, $"designs-{name}.png"));
        }

        foreach (double t in new[] { 0.4, 1.0, 1.7, 2.6, 4.0 })
        {
            var splash = new SplashView { Ready = 1.5 };
            splash.Show(t, t > 1.5 ? OverlayView.Sample : new Reading(), new Settings());
            Render(splash, Path.Combine(dir, $"splash-{t:0.0}.png".Replace(',', '.')), Brushes.Gray);
        }

        var app = new App { Last = new Reading { Values = new(OverlayView.Sample.Values), CpuName = "Ryzen 7 7800X3D", GpuName = "RTX 5070", VramTotal = 12, RamTotal = 32, All = [new("CPU", "Core", "Temperature", 64.2f, 40, 71), new("GPU", "Fan", "Fan", 1480, 0, 1600)] } };
        for (int i = 0; i < History.Length; i++) app.History.Add(new Reading { Values = OverlayView.Sample.Values.ToDictionary(p => p.Key, p => OverlayView.SampleHistory[p.Key][i]) });
        app.Overlay = new OverlayWindow(app);
        foreach (var (id, v) in OverlayView.Sample.Values) app.Peaks[id] = v * 1.1f;

        // the opening screen has to end by itself
        var splashed = new SplashWindow(app) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -6000 };
        var frame = new DispatcherFrame();
        int frames = 0;
        void Count(object? _, EventArgs __) => frames++;
        CompositionTarget.Rendering += Count;
        splashed.Closed += (_, _) => frame.Continue = false;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        splashed.Show();
        Dispatcher.PushFrame(frame);
        CompositionTarget.Rendering -= Count;
        Is(clock.Elapsed.TotalSeconds is > 3 and < 6, true, "opening screen length");
        Console.WriteLine($"opening screen: {clock.Elapsed.TotalSeconds:0.0} s at {frames / clock.Elapsed.TotalSeconds:0} FPS");

        app.Settings.Welcomed = true;
        app.Settings.Design = 30;
        app.ApplyTheme();
        // quitting closes the overlay before the main window, which still reports changes afterwards
        var gone = new OverlayWindow(app);
        new System.Windows.Interop.WindowInteropHelper(gone).EnsureHandle();
        gone.Close();
        gone.Refresh();

        string picked = "";
        var colors = MainWindow.PaletteBox(Colors.Orange, c => picked = c, () => { });
        ((TextBox)((StackPanel)colors.Child).Children[1]).Text = "#12";
        Is(picked, "", "half-typed color is not applied");
        ((Button)((System.Windows.Controls.Primitives.UniformGrid)((StackPanel)colors.Child).Children[0]).Children[7]).RaiseEvent(new(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Is(picked, "#FF6B5E", "swatch click");
        Render(colors, Path.Combine(dir, "colors.png"), Brushes.DimGray);

        // a misspelled theme brush would silently leave things transparent
        string source = Path.Combine(Path.GetDirectoryName(Here())!, "..", "UI");
        var names = Directory.GetFiles(source).SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "(?:\"|DynamicResource )([A-Za-z]+(?:Color[A-Za-z]*Brush|ButtonStyle))[\"}]").Select(m => m.Groups[1].Value)).Distinct();
        foreach (var n in names) Is(app.TryFindResource(n) != null, true, "theme has " + n);

        foreach (var (theme, turkish) in new[] { (ThemeMode.Dark, false), (ThemeMode.Light, true) })
        {
            app.Settings.AppTheme = theme.Value;
            app.ApplyTheme();
            Lang.Turkish = turkish;
            var w = new MainWindow(app) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -6000, Top = 0, ShowInTaskbar = false, ShowActivated = false };
            w.Show();
            var nav = w.Nav;
            for (int p = 0; p < 4; p++)
            {
                nav.SelectedIndex = p;
                w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                var root = (FrameworkElement)w.Content;
                // the window background is see-through (Mica), so stand in for it
                Save(root, root.RenderSize, Path.Combine(dir, $"page{p}-{(turkish ? "light" : "dark")}.png"), theme == ThemeMode.Dark ? new SolidColorBrush(Color.FromRgb(32, 32, 32)) : new SolidColorBrush(Color.FromRgb(243, 243, 243)), 1);
            }
            w.Nav.SelectedIndex = 1;
            for (int t = 0; t < 4; t++)
            {
                w.OpenTab(t);
                w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Save((FrameworkElement)w.Content, ((FrameworkElement)w.Content).RenderSize, Path.Combine(dir, $"tab{t}-{(turkish ? "light" : "dark")}.png"), theme == ThemeMode.Dark ? new SolidColorBrush(Color.FromRgb(32, 32, 32)) : new SolidColorBrush(Color.FromRgb(243, 243, 243)), 1);
            }
            w.Close();
        }
        app.Settings.Welcomed = false;
        var hello = new MainWindow(app) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -6000, Top = 0, ShowInTaskbar = false, ShowActivated = false };
        hello.Show();
        hello.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Save((FrameworkElement)hello.Content, ((FrameworkElement)hello.Content).RenderSize, Path.Combine(dir, "welcome.png"), new SolidColorBrush(Color.FromRgb(243, 243, 243)), 1);
        hello.Close();
        Console.WriteLine("pictures in " + dir);
    }
}
