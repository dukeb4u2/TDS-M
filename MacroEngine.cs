using System.Diagnostics;

namespace TDSMacroStudio;

public sealed class MacroEngine
{
    private readonly VisionService _vision;
    private readonly ProfileStore _store;
    private readonly GuidedLobbyRunner _guidedLobby;
    private readonly TdsGameDetector _tdsDetector;
    private readonly PauseController _pause = new();
    private readonly Action<string> _log;

    public bool IsRunning { get; private set; }
    public bool IsPaused => _pause.IsPaused;
    public MacroPhase? CurrentPhase { get; private set; }

    public MacroEngine(VisionService vision, ProfileStore store, BuiltInAssetStore assets,
        TdsGameDetector tdsDetector, Action<string> log)
    {
        _vision = vision;
        _store = store;
        _tdsDetector = tdsDetector;
        _log = log;
        _guidedLobby = new GuidedLobbyRunner(vision, store, assets, _pause, log);
    }

    public async Task RunWorkflowAsync(MacroProfile profile, CancellationToken cancellation)
    {
        if (IsRunning) throw new InvalidOperationException("A macro is already running.");
        IsRunning = true;
        _pause.Resume();
        var completedWins = 0;
        var returnToLobby = true;
        try
        {
            RequireRoblox(profile);
            _log($"Workflow started: {profile.Name} | {profile.GameMode} | {profile.MapName}");
            while (!cancellation.IsCancellationRequested)
            {
                if (returnToLobby)
                {
                    await _guidedLobby.RunEntryAsync(profile, cancellation);
                    if (!profile.GameMode.Equals("Special Modes", StringComparison.OrdinalIgnoreCase))
                    {
                        await _guidedLobby.NavigateToOverrideAsync(profile, cancellation);
                        await _guidedLobby.RunMapSelectionAsync(profile, cancellation);
                    }
                    await RunPhaseAsync(profile, MacroPhase.Align, false, cancellation);
                }

                var terminal = await RunPhaseAsync(profile, MacroPhase.Match, true, cancellation);
                if (terminal == TerminalState.None && HasTerminalTemplates(profile))
                {
                    _log("Match actions complete; watching for win or loss...");
                    terminal = await WaitForTerminalAsync(profile, profile.EndStateTimeoutMs, cancellation);
                }

                if (terminal == TerminalState.Loss)
                {
                    _log("LOSS recognized.");
                    await RunPhaseAsync(profile, MacroPhase.LossRecovery, false, cancellation);
                    returnToLobby = !profile.LossReplaysMatchOnly;
                }
                else
                {
                    if (terminal == TerminalState.Win) _log("WIN recognized.");
                    completedWins++;
                    returnToLobby = true;
                    if (!profile.Continuous || (profile.MaxCycles > 0 && completedWins >= profile.MaxCycles))
                        break;
                    if (!HasTerminalTemplates(profile))
                        _log("No win/loss templates configured; repeating the full workflow.");
                }
            }
            _log($"Workflow stopped after {completedWins} completed cycle(s).");
        }
        catch (OperationCanceledException)
        {
            _log("Workflow cancelled.");
        }
        finally
        {
            _pause.Resume();
            CurrentPhase = null;
            IsRunning = false;
            InputPlayer.ReleaseSafetyKeys();
        }
    }

    public async Task NavigateToMapSelectionAsync(MacroProfile profile,
        CancellationToken cancellation)
    {
        if (IsRunning) throw new InvalidOperationException("A macro is already running.");
        IsRunning = true;
        _pause.Resume();
        CurrentPhase = MacroPhase.Lobby;
        try
        {
            RequireRoblox(profile);
            _log("Navigation test started. It will stop after the map-selection world is recognized.");
            await _guidedLobby.RunToMapSelectionAsync(profile, cancellation);
            _log("Navigation test complete.");
        }
        finally
        {
            _pause.Resume();
            CurrentPhase = null;
            IsRunning = false;
            InputPlayer.ReleaseSafetyKeys();
        }
    }

    public async Task<TerminalState> RunPhaseAsync(MacroProfile profile, MacroPhase phase,
        bool watchTerminal, CancellationToken cancellation, VisionTemplate? stopWhenVisible = null)
    {
        RequireRoblox(profile);
        CurrentPhase = phase;
        var actions = profile.Phases[phase].ToList();
        _log($"{phase}: {actions.Count} action(s)");
        var nextVisionCheck = Stopwatch.StartNew();

        foreach (var action in actions)
        {
            await _pause.WaitIfPausedAsync(cancellation);
            if (stopWhenVisible is not null && _guidedLobby.IsVisible(profile, stopWhenVisible))
            {
                InputPlayer.ReleaseSafetyKeys();
                _log($"{phase}: visual stop '{stopWhenVisible.Name}' reached.");
                return TerminalState.None;
            }
            var delayResult = await DelayWithChecks(profile, action.DelayMs, watchTerminal,
                nextVisionCheck, cancellation, stopWhenVisible);
            if (delayResult.Stop)
            {
                InputPlayer.ReleaseSafetyKeys();
                _log($"{phase}: visual stop '{stopWhenVisible!.Name}' reached.");
                return TerminalState.None;
            }
            if (delayResult.Terminal != TerminalState.None) return delayResult.Terminal;

            switch (action.Kind)
            {
                case MacroActionKind.WaitForImage:
                await WaitForImageAsync(profile, action, false, cancellation);
                break;
                case MacroActionKind.ClickImage:
                    await WaitForImageAsync(profile, action, true, cancellation);
                    break;
                case MacroActionKind.MoveUntilImage:
                    await MoveUntilImageAsync(profile, action, cancellation);
                    break;
                case MacroActionKind.Note:
                    if (!string.IsNullOrWhiteSpace(action.Comment)) _log($"{phase}: {action.Comment}");
                    break;
                default:
                    InputPlayer.Perform(action);
                    break;
            }
        }
        return TerminalState.None;
    }

    private readonly record struct DelayResult(TerminalState Terminal, bool Stop);

    private async Task<DelayResult> DelayWithChecks(MacroProfile profile, int delayMs, bool watchTerminal,
        Stopwatch sinceCheck, CancellationToken cancellation, VisionTemplate? stopWhenVisible)
    {
        var remaining = Math.Max(0, delayMs);
        while (remaining > 0)
        {
            var checksScreen = watchTerminal || stopWhenVisible is not null;
            var chunk = Math.Min(remaining, checksScreen ? profile.VisionPollMs : 1_000);
            await _pause.DelayAsync(chunk, cancellation);
            remaining -= chunk;
            if (checksScreen && sinceCheck.ElapsedMilliseconds >= profile.VisionPollMs)
            {
                sinceCheck.Restart();
                if (stopWhenVisible is not null && _guidedLobby.IsVisible(profile, stopWhenVisible))
                    return new DelayResult(TerminalState.None, true);
                if (watchTerminal)
                {
                    var terminal = DetectTerminal(profile);
                    if (terminal != TerminalState.None) return new DelayResult(terminal, false);
                }
            }
        }
        return new DelayResult(TerminalState.None, false);
    }

    private async Task WaitForImageAsync(MacroProfile profile, MacroAction action, bool click,
        CancellationToken cancellation)
    {
        var template = ResolveTemplate(profile, action.TemplateId);
        var elapsed = 0;
        _log($"{(click ? "Find + click" : "Wait")}: {template.Name}");
        while (elapsed < action.TimeoutMs)
        {
            cancellation.ThrowIfCancellationRequested();
            await _pause.WaitIfPausedAsync(cancellation);
            var match = _vision.Find(profile, template, _store);
            if (match.Found)
            {
                _log($"Found {template.Name} at {match.Score:P1}");
                if (click) InputPlayer.Click(match.ScreenCenter);
                return;
            }
            await _pause.DelayAsync(profile.VisionPollMs, cancellation);
            elapsed += profile.VisionPollMs;
        }
        throw new TimeoutException($"Timed out waiting for image '{template.Name}'.");
    }

    private async Task MoveUntilImageAsync(MacroProfile profile, MacroAction action,
        CancellationToken cancellation)
    {
        var template = ResolveTemplate(profile, action.TemplateId);
        var elapsed = 0;
        _log($"Move {(Keys)action.VirtualKey} until {template.Name}");
        while (elapsed < action.TimeoutMs)
        {
            cancellation.ThrowIfCancellationRequested();
            await _pause.WaitIfPausedAsync(cancellation);
            var match = _vision.Find(profile, template, _store);
            if (match.Found)
            {
                _log($"Checkpoint {template.Name} reached at {match.Score:P1}");
                return;
            }
            InputPlayer.Key(action.VirtualKey, true);
            try { await _pause.DelayAsync(Math.Clamp(action.PulseMs, 30, 2_000), cancellation); }
            finally { InputPlayer.Key(action.VirtualKey, false); }
            await _pause.DelayAsync(80, cancellation);
            elapsed += Math.Clamp(action.PulseMs, 30, 2_000) + 80;
        }
        throw new TimeoutException($"Could not reach visual checkpoint '{template.Name}'.");
    }

    private async Task<TerminalState> WaitForTerminalAsync(MacroProfile profile, int timeoutMs,
        CancellationToken cancellation)
    {
        var elapsed = 0;
        while (elapsed < timeoutMs)
        {
            cancellation.ThrowIfCancellationRequested();
            await _pause.WaitIfPausedAsync(cancellation);
            var terminal = DetectTerminal(profile);
            if (terminal != TerminalState.None) return terminal;
            await _pause.DelayAsync(profile.VisionPollMs, cancellation);
            elapsed += profile.VisionPollMs;
        }
        throw new TimeoutException("Timed out waiting for a win or loss screen.");
    }

    private TerminalState DetectTerminal(MacroProfile profile)
    {
        if (!string.IsNullOrWhiteSpace(profile.WinTemplateId))
        {
            var template = profile.Templates.FirstOrDefault(t => t.Id == profile.WinTemplateId);
            if (template is not null && _vision.Find(profile, template, _store).Found)
                return TerminalState.Win;
        }
        if (!string.IsNullOrWhiteSpace(profile.LossTemplateId))
        {
            var template = profile.Templates.FirstOrDefault(t => t.Id == profile.LossTemplateId);
            if (template is not null && _vision.Find(profile, template, _store).Found)
                return TerminalState.Loss;
        }
        return TerminalState.None;
    }

    private static bool HasTerminalTemplates(MacroProfile profile) =>
        !string.IsNullOrWhiteSpace(profile.WinTemplateId) ||
        !string.IsNullOrWhiteSpace(profile.LossTemplateId);

    private static VisionTemplate ResolveTemplate(MacroProfile profile, string? id) =>
        profile.Templates.FirstOrDefault(t => t.Id == id) ??
        throw new InvalidOperationException("This vision action refers to a missing template.");

    public void TogglePause()
    {
        if (!IsRunning) return;
        if (_pause.IsPaused)
        {
            if (_pause.Resume()) _log("Playback resumed.");
        }
        else if (_pause.Pause())
        {
            InputPlayer.ReleaseSafetyKeys();
            _log("Playback paused.");
        }
    }

    private void RequireRoblox(MacroProfile profile)
    {
        var detection = _tdsDetector.DetectForAutomation(profile.FocusRoblox);
        if (detection.State == TdsTargetState.NotRunning)
            throw new InvalidOperationException(
                "Roblox is not open. Start Tower Defense Simulator in the Roblox desktop client first.");
        if (!detection.IsTds)
            throw new InvalidOperationException(
                "Roblox is open, but Tower Defense Simulator was not recognized. " +
                "The Roblox home screen is not accepted as an automation target.");
    }
}
