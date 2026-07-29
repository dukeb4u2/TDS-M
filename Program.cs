namespace TDSMacroStudio;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains("--tds-detect", StringComparer.OrdinalIgnoreCase))
        {
            Environment.ExitCode = NavigationSmokeTest.Detect() ? 0 : 2;
            return;
        }
        if (args.Contains("--navigate-map-selection", StringComparer.OrdinalIgnoreCase))
        {
            NavigationSmokeTest.NavigateToMapSelection(
                GetOption(args, "--mode", "Survival"),
                GetOption(args, "--difficulty", "Frost"),
                GetOption(args, "--squad", "Solo"));
            return;
        }
        var fixtureIndex = Array.FindIndex(args,
            value => value.Equals("--vision-fixtures", StringComparison.OrdinalIgnoreCase));
        if (fixtureIndex >= 0)
        {
            if (fixtureIndex + 1 >= args.Length)
                throw new ArgumentException("--vision-fixtures requires a screenshot directory.");
            VisionFixtureTest.Run(args[fixtureIndex + 1]);
            return;
        }
        if (args.Contains("--self-test", StringComparer.OrdinalIgnoreCase))
        {
            SelfTest.Run();
            return;
        }
        CrashReporter.Log("Starting TDS Macro Studio.");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            CrashReporter.Log("UNHANDLED", e.ExceptionObject as Exception);
        try
        {
            ApplicationConfiguration.Initialize();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) =>
            {
                CrashReporter.Log("UI ERROR", e.Exception);
                MessageBox.Show($"{e.Exception.Message}\n\nDetails were saved to:\n{CrashReporter.LogPath}",
                    "TDS Macro Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            using var form = new MainForm();
            form.Shown += (_, _) =>
            {
                CrashReporter.Log("Main window ready.");
                if (args.Contains("--mini", StringComparer.OrdinalIgnoreCase))
                    form.StartInMiniMode();
            };
            Application.Run(form);
        }
        catch (Exception error)
        {
            CrashReporter.Log("STARTUP FAILURE", error);
            MessageBox.Show($"TDS Macro Studio could not start:\n\n{error.Message}\n\nDetails:\n{CrashReporter.LogPath}",
                "TDS Macro Studio startup error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string GetOption(string[] args, string name, string fallback)
    {
        var index = Array.FindIndex(args,
            value => value.Equals(name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
    }
}

internal static class CrashReporter
{
    private static readonly object Gate = new();
    public static string LogPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TDSMacroStudio", "startup.log");

    public static void Log(string message, Exception? error = null)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                File.AppendAllText(LogPath,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}" +
                    (error is null ? "" : error + Environment.NewLine));
            }
        }
        catch { }
    }
}

internal static class SelfTest
{
    public static void Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "TDSMacroStudioSelfTest", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ProfileStore(root);
            var profile = new MacroProfile
            {
                Name = "Self Test",
                MapName = "Crossroads",
                AlwaysOnTop = true
            };
            profile.Phases[MacroPhase.Match].Add(new MacroAction
            {
                Kind = MacroActionKind.KeyDown,
                VirtualKey = (int)Keys.W,
                DelayMs = 125
            });
            store.Save(profile);
            var loaded = store.LoadAll().Single();
            if (loaded.Name != profile.Name ||
                loaded.Phases[MacroPhase.Match].Single().VirtualKey != (int)Keys.W ||
                !loaded.AlwaysOnTop)
                throw new InvalidOperationException("Profile serialization round-trip failed.");
            using var source = new Bitmap(80, 60);
            using var target = new Bitmap(18, 13);
            using (var graphics = Graphics.FromImage(source))
                graphics.Clear(Color.FromArgb(30, 35, 45));
            for (var y = 0; y < target.Height; y++)
            for (var x = 0; x < target.Width; x++)
            {
                var pixel = Color.FromArgb((x * 29 + y * 17) % 256, (x * 7 + y * 41) % 256,
                    (x * 53 + y * 11) % 256);
                target.SetPixel(x, y, pixel);
                source.SetPixel(31 + x, 22 + y, pixel);
            }
            var visionMatch = VisionService.MatchForTest(source, target, 0.95);
            if (!visionMatch.Found || Math.Abs(visionMatch.ScreenBounds.X - 31) > 1 ||
                Math.Abs(visionMatch.ScreenBounds.Y - 22) > 1)
                throw new InvalidOperationException($"Managed vision matching failed: score={visionMatch.Score:F4}, " +
                    $"location={visionMatch.ScreenBounds.X},{visionMatch.ScreenBounds.Y}.");
            var builtIns = new BuiltInAssetStore(Path.Combine(root, "builtins"));
            if (builtIns.Maps.RegularMaps.Count < 60 || builtIns.Maps.HardcoreMaps.Count != 4 ||
                !File.Exists(builtIns.Ui("play").FileName) ||
                !File.Exists(builtIns.Ui("tds_players_label").FileName) ||
                !File.Exists(builtIns.Ui("vip_computer_survival").FileName) ||
                !File.Exists(builtIns.Ui("vip_computer_hardcore").FileName))
                throw new InvalidOperationException("Built-in TDS UI/map assets failed validation.");
            var pause = new PauseController();
            if (!pause.Pause() || !pause.IsPaused)
                throw new InvalidOperationException("Pause controller did not enter the paused state.");
            using (var pausedCancellation = new CancellationTokenSource(30))
            {
                try
                {
                    pause.WaitIfPausedAsync(pausedCancellation.Token).GetAwaiter().GetResult();
                    throw new InvalidOperationException("Paused playback did not wait.");
                }
                catch (OperationCanceledException)
                {
                    // Expected: the gate remained paused until cancellation.
                }
            }
            if (!pause.Resume() || pause.IsPaused)
                throw new InvalidOperationException("Pause controller did not resume.");
            pause.WaitIfPausedAsync(CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine("SELF-TEST PASS");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
