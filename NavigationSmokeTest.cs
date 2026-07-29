namespace TDSMacroStudio;

internal static class NavigationSmokeTest
{
    public static bool Detect()
    {
        using var vision = new VisionService();
        var store = new ProfileStore();
        var assets = new BuiltInAssetStore();
        var detector = new TdsGameDetector(vision, store, assets);
        var result = detector.Detect(allowRecentValidation: false);
        Console.WriteLine(
            $"TDS DETECTION: {result.State} | {result.Score:P1} | {result.Marker} | " +
            $"{result.ClientBounds.Width}x{result.ClientBounds.Height}");
        return result.IsTds;
    }

    public static void NavigateToMapSelection(string gameMode, string difficulty, string squadSize)
    {
        using var vision = new VisionService();
        var store = new ProfileStore();
        var assets = new BuiltInAssetStore();
        var detector = new TdsGameDetector(vision, store, assets);
        var profile = new MacroProfile
        {
            Name = "Map-selection smoke test",
            GameMode = gameMode,
            Difficulty = difficulty,
            SquadSize = squadSize,
            FocusRoblox = true,
            VisionPollMs = 250,
            TeleportWaitMs = 8_000,
            Continuous = false
        };
        var engine = new MacroEngine(vision, store, assets, detector,
            message => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {message}"));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        engine.NavigateToMapSelectionAsync(profile, cancellation.Token).GetAwaiter().GetResult();
    }
}
