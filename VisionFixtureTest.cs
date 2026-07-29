using System.Drawing.Imaging;
using System.Drawing.Drawing2D;

namespace TDSMacroStudio;

internal static class VisionFixtureTest
{
    public static string ResultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TDSMacroStudio", "vision-fixture-test.log");

    private sealed record Fixture(
        string Screenshot,
        TdsScreenState? ExpectedState,
        string GameMode,
        string Difficulty,
        params string[] TemplateIds);

    private static readonly Fixture[] Fixtures =
    [
        new("main menu.png", TdsScreenState.MainLobby, "Survival", "Frost",
            "play", "tds_players_label"),
        new("Game mode selection screen.png", TdsScreenState.GameModeSelection, "Survival", "Frost",
            "mode_hardcore", "mode_survival", "mode_special"),
        new("Hardcore difficulty.png", TdsScreenState.HardcoreDifficulty, "Hardcore", "Hardcore",
            "difficulty_hardcore"),
        new("Survival selection screen.png", TdsScreenState.SurvivalDifficulty, "Survival", "Frost",
            "difficulty_easy", "difficulty_casual",
            "difficulty_intermediate", "difficulty_molten", "difficulty_fallen", "difficulty_frost"),
        new("Hardcore squad size.png", TdsScreenState.SquadSelection, "Hardcore", "Hardcore",
            "squad_solo", "squad_duo", "squad_trio"),
        new("Squad size survival screen.png", TdsScreenState.SquadSelection, "Survival", "Frost",
            "squad_solo", "squad_duo", "squad_trio", "squad_quad"),
        new("Special modes selection screen.png", TdsScreenState.SpecialModeSelection,
            "Special Modes", "Frost", "special_badlands", "special_polluted", "special_pizza"),
        new("Survival map selection.png", TdsScreenState.MapSelection, "Survival", "Frost",
            "ready", "vip_computer_survival"),
        new("Hardcore map selection.png", TdsScreenState.MapSelection, "Hardcore", "Hardcore",
            "ready", "vip_computer_hardcore"),
        new("E popup.png", TdsScreenState.OverridePrompt, "Hardcore", "Hardcore",
            "override_e_prompt"),
        new("Override map popup.png", TdsScreenState.OverridePopup, "Hardcore", "Hardcore",
            "override_popup", "filter_all", "filter_easy",
            "filter_normal", "filter_hard", "filter_insane"),
        new("Modifiers.png", null, "Hardcore", "Hardcore",
            "modifier_glass", "modifier_limitation", "vote_modifiers")
    ];

    public static void Run(string screenshotRoot)
    {
        if (!Directory.Exists(screenshotRoot))
            throw new DirectoryNotFoundException($"Screenshot fixture directory not found: {screenshotRoot}");

        var assetRoot = Path.Combine(Path.GetTempPath(), "TDSMacroStudioFixtureAssets",
            Guid.NewGuid().ToString("N"));
        try
        {
            var assets = new BuiltInAssetStore(assetRoot);
            using var vision = new VisionService();
            var store = new ProfileStore(Path.Combine(assetRoot, "profiles"));
            var recognizer = new TdsScreenRecognizer(vision, store, assets);
            var failures = new List<string>();
            var report = new List<string>
            {
                $"TDS Macro Studio vision fixture test - {DateTime.Now:O}",
                $"Screenshots: {screenshotRoot}"
            };
            foreach (var fixture in Fixtures)
            {
                var path = Path.Combine(screenshotRoot, fixture.Screenshot);
                if (!File.Exists(path))
                {
                    failures.Add($"missing screenshot: {fixture.Screenshot}");
                    continue;
                }

                using var screenshot = new Bitmap(path);
                using var client = CropRobloxClient(screenshot, assets.Maps.ReferenceClientHeight);
                var profile = new MacroProfile
                {
                    GameMode = fixture.GameMode,
                    Difficulty = fixture.Difficulty
                };
                foreach (var id in fixture.TemplateIds)
                {
                    var template = assets.Ui(id, .68);
                    var match = vision.FindInClientBitmapForTest(client, template, template.FileName);
                    Report(report, $"{fixture.Screenshot} | {id} | {match.Score:P1} | " +
                                   $"{match.ScreenBounds.X},{match.ScreenBounds.Y}");
                    if (!match.Found)
                        failures.Add($"{fixture.Screenshot}: {id} scored {match.Score:P1}");
                }

                if (fixture.ExpectedState is not null)
                {
                    var screen = recognizer.RecognizeClientBitmapForTest(profile, client);
                    Report(report,
                        $"{fixture.Screenshot} | STATE | {screen.State} | {screen.Score:P1}");
                    if (screen.State != fixture.ExpectedState)
                        failures.Add(
                            $"{fixture.Screenshot}: expected {fixture.ExpectedState}, got " +
                            $"{screen.State} ({screen.Marker} {screen.Score:P1})");

                    foreach (var scale in new[] { .90, 1.10 })
                    {
                        using var resized = ResizeClient(client, scale);
                        var scaledScreen = recognizer.RecognizeClientBitmapForTest(profile, resized);
                        Report(report,
                            $"{fixture.Screenshot} | STATE {scale:P0} | {scaledScreen.State} | " +
                            $"{scaledScreen.Score:P1}");
                        if (scaledScreen.State != fixture.ExpectedState)
                            failures.Add(
                                $"{fixture.Screenshot} at {scale:P0}: expected {fixture.ExpectedState}, " +
                                $"got {scaledScreen.State} ({scaledScreen.Marker} {scaledScreen.Score:P1})");
                    }
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(ResultPath)!);
            if (failures.Count > 0)
            {
                report.Add("FAILURES:");
                report.AddRange(failures.Select(failure => "- " + failure));
                File.WriteAllLines(ResultPath, report);
                throw new InvalidOperationException(
                    "Vision fixture validation failed:\n- " + string.Join("\n- ", failures));
            }
            Report(report, "VISION FIXTURE TEST PASS");
            File.WriteAllLines(ResultPath, report);
        }
        finally
        {
            if (Directory.Exists(assetRoot)) Directory.Delete(assetRoot, true);
        }
    }

    private static void Report(List<string> report, string line)
    {
        report.Add(line);
        Console.WriteLine(line);
    }

    private static Bitmap CropRobloxClient(Bitmap screenshot, int expectedClientHeight)
    {
        if (screenshot.Height == expectedClientHeight)
            return screenshot.Clone(new Rectangle(Point.Empty, screenshot.Size),
                PixelFormat.Format24bppRgb);

        var titleBarHeight = screenshot.Height - expectedClientHeight;
        if (titleBarHeight is >= 0 and <= 80)
            return screenshot.Clone(new Rectangle(0, titleBarHeight, screenshot.Width,
                expectedClientHeight), PixelFormat.Format24bppRgb);

        throw new InvalidOperationException(
            $"Screenshot {screenshot.Width}x{screenshot.Height} cannot be normalized to " +
            $"a {expectedClientHeight}px Roblox client.");
    }

    private static Bitmap ResizeClient(Bitmap source, double scale)
    {
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));
        var resized = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(resized);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.DrawImage(source, new Rectangle(0, 0, width, height));
        return resized;
    }
}
