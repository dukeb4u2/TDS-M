using System.Diagnostics;

namespace TDSMacroStudio;

public sealed class GuidedLobbyRunner
{
    private readonly VisionService _vision;
    private readonly ProfileStore _store;
    private readonly BuiltInAssetStore _assets;
    private readonly Action<string> _log;

    public GuidedLobbyRunner(VisionService vision, ProfileStore store, BuiltInAssetStore assets,
        Action<string> log)
    {
        _vision = vision;
        _store = store;
        _assets = assets;
        _log = log;
    }

    public VisionTemplate OverridePrompt => _assets.Ui("override_e_prompt", .70);

    public async Task RunEntryAsync(MacroProfile profile, CancellationToken cancellation)
    {
        _log($"Smart lobby: {profile.GameMode} | {DescribeMode(profile)} | {profile.SquadSize}");
        await TryClickUiAsync(profile, "play", 4_000, cancellation);
        await ClickUiAsync(profile, profile.GameMode.ToLowerInvariant() switch
        {
            "hardcore" => "mode_hardcore",
            "special modes" => "mode_special",
            _ => "mode_survival"
        }, 30_000, cancellation);

        if (profile.GameMode.Equals("Hardcore", StringComparison.OrdinalIgnoreCase))
        {
            await ClickUiAsync(profile, "difficulty_hardcore", 20_000, cancellation);
            if (profile.SquadSize.Equals("Quad", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Hardcore supports Solo, Duo, or Trio—not Quad.");
        }
        else if (profile.GameMode.Equals("Special Modes", StringComparison.OrdinalIgnoreCase))
        {
            await ClickUiAsync(profile, profile.SpecialMode.ToLowerInvariant() switch
            {
                "polluted wasteland ii" => "special_polluted",
                "pizza party" => "special_pizza",
                _ => "special_badlands"
            }, 20_000, cancellation);
        }
        else
        {
            await ClickUiAsync(profile, "difficulty_" + profile.Difficulty.ToLowerInvariant(),
                20_000, cancellation);
        }

        await ClickUiAsync(profile, "squad_" + profile.SquadSize.ToLowerInvariant(),
            20_000, cancellation);
        _log($"Matchmaking selected; waiting {profile.TeleportWaitMs / 1000d:0.#} seconds for teleport...");
        await Task.Delay(profile.TeleportWaitMs, cancellation);
    }

    public async Task RunMapSelectionAsync(MacroProfile profile, CancellationToken cancellation)
    {
        if (!profile.UseVipOverride)
        {
            _log("VIP override disabled; the recorded MapRoute must vote for a displayed map.");
            await ClickUiAsync(profile, "ready", 60_000, cancellation);
            await Task.Delay(profile.TeleportWaitMs, cancellation);
            return;
        }

        var prompt = await WaitForAsync(profile, OverridePrompt, 60_000, cancellation);
        if (!prompt.Found)
            throw new TimeoutException("VIP Override Map prompt was not found. Record or repair the MapRoute phase so it reaches the computer.");
        _log($"VIP computer reached ({prompt.Score:P0}); opening override.");
        InputPlayer.Key((int)Keys.E, true);
        await Task.Delay(65, cancellation);
        InputPlayer.Key((int)Keys.E, false);
        await WaitForUiAsync(profile, "override_popup", 15_000, cancellation);

        var map = _assets.FindMap(profile) ??
            throw new InvalidOperationException($"Map '{profile.MapName}' is missing from the built-in map catalog.");
        if (profile.GameMode.Equals("Survival", StringComparison.OrdinalIgnoreCase))
        {
            var filter = map.Difficulty.ToLowerInvariant() switch
            {
                "veryeasy" or "very easy" or "easy" => "filter_easy",
                "hard" => "filter_hard",
                "insane" => "filter_insane",
                _ => "filter_normal"
            };
            await ClickUiAsync(profile, filter, 10_000, cancellation);
            await Task.Delay(400, cancellation);
        }

        var mapTemplate = _assets.Map(map,
            profile.GameMode.Equals("Hardcore", StringComparison.OrdinalIgnoreCase));
        var mapMatch = await WaitForAsync(profile, mapTemplate, 20_000, cancellation);
        if (!mapMatch.Found)
            throw new TimeoutException($"Could not visually locate the map icon for {map.Name}. Best score: {mapMatch.Score:P0}.");
        InputPlayer.Click(mapMatch.ScreenCenter);
        _log($"Selected map: {map.Name} [{map.Difficulty}, {BuiltInAssetStore.RewardScale(map.Difficulty):0.##}x map reward]");
        await Task.Delay(700, cancellation);

        if (profile.StrategyOutcome.Equals("Win", StringComparison.OrdinalIgnoreCase) &&
            (profile.UseGlassModifier || profile.UseCommittedModifier || profile.UseLimitationModifier))
        {
            await ClickUiAsync(profile, "modifiers_button", 15_000, cancellation);
            await Task.Delay(500, cancellation);
            if (profile.UseGlassModifier)
                await ClickUiAsync(profile, "modifier_glass", 10_000, cancellation);
            if (profile.UseCommittedModifier)
                await ClickUiAsync(profile, "modifier_committed", 10_000, cancellation);
            if (profile.UseLimitationModifier)
                await ClickUiAsync(profile, "modifier_limitation", 10_000, cancellation);
            await ClickUiAsync(profile, "vote_modifiers", 10_000, cancellation);
            _log("Submitted the selected win-strategy modifiers.");
            await Task.Delay(500, cancellation);
        }
        else if (profile.StrategyOutcome.Equals("Loss", StringComparison.OrdinalIgnoreCase))
        {
            _log("Death strategy selected; modifiers skipped.");
        }

        await ClickUiAsync(profile, "ready", 30_000, cancellation);
        _log($"Ready selected; waiting {profile.TeleportWaitMs / 1000d:0.#} seconds for the match...");
        await Task.Delay(profile.TeleportWaitMs, cancellation);
    }

    public bool IsVisible(MacroProfile profile, VisionTemplate template) =>
        _vision.Find(profile, template, _store).Found;

    private async Task ClickUiAsync(MacroProfile profile, string id, int timeoutMs,
        CancellationToken cancellation)
    {
        var template = _assets.Ui(id);
        var match = await WaitForAsync(profile, template, timeoutMs, cancellation);
        if (!match.Found)
            throw new TimeoutException($"Could not find '{template.Name}' on the TDS screen. Best score: {match.Score:P0}.");
        InputPlayer.Click(match.ScreenCenter);
        _log($"Clicked {template.Name} ({match.Score:P0}).");
        await Task.Delay(350, cancellation);
    }

    private async Task<bool> TryClickUiAsync(MacroProfile profile, string id, int timeoutMs,
        CancellationToken cancellation)
    {
        var template = _assets.Ui(id);
        var match = await WaitForAsync(profile, template, timeoutMs, cancellation);
        if (!match.Found) return false;
        InputPlayer.Click(match.ScreenCenter);
        _log($"Clicked {template.Name} ({match.Score:P0}).");
        await Task.Delay(350, cancellation);
        return true;
    }

    private async Task WaitForUiAsync(MacroProfile profile, string id, int timeoutMs,
        CancellationToken cancellation)
    {
        var match = await WaitForAsync(profile, _assets.Ui(id), timeoutMs, cancellation);
        if (!match.Found)
            throw new TimeoutException($"Timed out waiting for the '{id.Replace('_', ' ')}' screen.");
    }

    private async Task<VisionMatch> WaitForAsync(MacroProfile profile, VisionTemplate template,
        int timeoutMs, CancellationToken cancellation)
    {
        var clock = Stopwatch.StartNew();
        var best = new VisionMatch(false, 0, Point.Empty, Rectangle.Empty);
        while (clock.ElapsedMilliseconds < timeoutMs)
        {
            cancellation.ThrowIfCancellationRequested();
            var match = _vision.Find(profile, template, _store);
            if (match.Score > best.Score) best = match;
            if (match.Found) return match;
            await Task.Delay(profile.VisionPollMs, cancellation);
        }
        return best;
    }

    private static string DescribeMode(MacroProfile profile) =>
        profile.GameMode.Equals("Special Modes", StringComparison.OrdinalIgnoreCase)
            ? profile.SpecialMode
            : profile.GameMode.Equals("Survival", StringComparison.OrdinalIgnoreCase)
                ? profile.Difficulty
                : "Hardcore";
}
