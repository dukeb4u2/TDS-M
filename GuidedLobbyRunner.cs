namespace TDSMacroStudio;

public sealed class GuidedLobbyRunner
{
    private readonly VisionService _vision;
    private readonly ProfileStore _store;
    private readonly BuiltInAssetStore _assets;
    private readonly PauseController _pause;
    private readonly Action<string> _log;

    public GuidedLobbyRunner(VisionService vision, ProfileStore store, BuiltInAssetStore assets,
        PauseController pause, Action<string> log)
    {
        _vision = vision;
        _store = store;
        _assets = assets;
        _pause = pause;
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
        await _pause.DelayAsync(profile.TeleportWaitMs, cancellation);
    }

    public async Task NavigateToOverrideAsync(MacroProfile profile, CancellationToken cancellation)
    {
        _log("Smart lobby: navigating to the VIP map override computer.");
        var prompt = OverridePrompt;
        var computer = _assets.Ui(
            profile.GameMode.Equals("Hardcore", StringComparison.OrdinalIgnoreCase)
                ? "vip_computer_hardcore"
                : "vip_computer_survival",
            .62);
        var attempts = 0;
        var landmarkSeen = false;
        var lastLateralKey = (int)Keys.D;
        while (attempts++ < 70)
        {
            cancellation.ThrowIfCancellationRequested();
            await _pause.WaitIfPausedAsync(cancellation);
            var promptMatch = _vision.Find(profile, prompt, _store);
            if (promptMatch.Found)
            {
                InputPlayer.ReleaseSafetyKeys();
                _log($"VIP computer reached ({promptMatch.Score:P0}).");
                return;
            }

            var computerMatch = _vision.Find(profile, computer, _store);
            landmarkSeen |= computerMatch.Found;
            var lateralKey = 0;
            if (computerMatch.Found && NativeMethods.TryGetRobloxClient(out _, out var client))
            {
                var offset = computerMatch.ScreenCenter.X -
                             (client.Left + client.Width / 2);
                if (offset > client.Width * .055) lateralKey = (int)Keys.D;
                else if (offset < -client.Width * .055) lateralKey = (int)Keys.A;
                lastLateralKey = lateralKey;
            }
            else
            {
                // Retain the latest steering direction when the changing scale
                // makes the far landmark temporarily disappear. Both selection
                // worlds initially place the computer forward-right.
                lateralKey = landmarkSeen ? lastLateralKey : (int)Keys.D;
            }

            InputPlayer.Key((int)Keys.W, true);
            if (lateralKey != 0) InputPlayer.Key(lateralKey, true);
            try
            {
                await _pause.DelayAsync(220, cancellation);
            }
            finally
            {
                InputPlayer.Key((int)Keys.W, false);
                if (lateralKey != 0) InputPlayer.Key(lateralKey, false);
            }
            await _pause.DelayAsync(80, cancellation);
        }

        throw new TimeoutException(
            "The automatic VIP route could not reach the Override Map prompt. " +
            "Keep the default camera direction and UI scale, then try again.");
    }

    public async Task RunMapSelectionAsync(MacroProfile profile, CancellationToken cancellation)
    {
        var prompt = await WaitForAsync(profile, OverridePrompt, 8_000, cancellation);
        if (!prompt.Found)
            throw new TimeoutException("The VIP Override Map prompt disappeared before it could be opened.");
        _log($"Opening VIP override ({prompt.Score:P0}).");
        InputPlayer.Key((int)Keys.E, true);
        await _pause.DelayAsync(65, cancellation);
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
            await _pause.DelayAsync(400, cancellation);
        }

        var mapTemplate = _assets.Map(map,
            profile.GameMode.Equals("Hardcore", StringComparison.OrdinalIgnoreCase));
        var mapMatch = await WaitForAsync(profile, mapTemplate, 20_000, cancellation);
        if (!mapMatch.Found)
            throw new TimeoutException($"Could not visually locate the map icon for {map.Name}. Best score: {mapMatch.Score:P0}.");
        InputPlayer.Click(mapMatch.ScreenCenter);
        _log($"Selected map: {map.Name} [{map.Difficulty}, {BuiltInAssetStore.RewardScale(map.Difficulty):0.##}x map reward]");
        await _pause.DelayAsync(700, cancellation);

        if (profile.StrategyOutcome.Equals("Win", StringComparison.OrdinalIgnoreCase) &&
            (profile.UseGlassModifier || profile.UseCommittedModifier || profile.UseLimitationModifier))
        {
            await ClickUiAsync(profile, "modifiers_button", 15_000, cancellation);
            await _pause.DelayAsync(500, cancellation);
            if (profile.UseGlassModifier)
                await ClickUiAsync(profile, "modifier_glass", 10_000, cancellation);
            if (profile.UseCommittedModifier)
                await ClickUiAsync(profile, "modifier_committed", 10_000, cancellation);
            if (profile.UseLimitationModifier)
                await ClickUiAsync(profile, "modifier_limitation", 10_000, cancellation);
            await ClickUiAsync(profile, "vote_modifiers", 10_000, cancellation);
            _log("Submitted the selected win-strategy modifiers.");
            await _pause.DelayAsync(500, cancellation);
        }
        else if (profile.StrategyOutcome.Equals("Loss", StringComparison.OrdinalIgnoreCase))
        {
            _log("Death strategy selected; modifiers skipped.");
        }

        await ClickUiAsync(profile, "ready", 30_000, cancellation);
        _log($"Ready selected; waiting {profile.TeleportWaitMs / 1000d:0.#} seconds for the match...");
        await _pause.DelayAsync(profile.TeleportWaitMs, cancellation);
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
        await _pause.DelayAsync(350, cancellation);
    }

    private async Task<bool> TryClickUiAsync(MacroProfile profile, string id, int timeoutMs,
        CancellationToken cancellation)
    {
        var template = _assets.Ui(id);
        var match = await WaitForAsync(profile, template, timeoutMs, cancellation);
        if (!match.Found) return false;
        InputPlayer.Click(match.ScreenCenter);
        _log($"Clicked {template.Name} ({match.Score:P0}).");
        await _pause.DelayAsync(350, cancellation);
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
        var elapsed = 0;
        var best = new VisionMatch(false, 0, Point.Empty, Rectangle.Empty);
        while (elapsed < timeoutMs)
        {
            cancellation.ThrowIfCancellationRequested();
            await _pause.WaitIfPausedAsync(cancellation);
            var match = _vision.Find(profile, template, _store);
            if (match.Score > best.Score) best = match;
            if (match.Found) return match;
            await _pause.DelayAsync(profile.VisionPollMs, cancellation);
            elapsed += profile.VisionPollMs;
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
