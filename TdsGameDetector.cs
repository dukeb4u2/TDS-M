namespace TDSMacroStudio;

public enum TdsTargetState
{
    NotRunning,
    RobloxOnly,
    TdsDetected
}

public sealed record TdsDetectionResult(
    TdsTargetState State,
    Rectangle ClientBounds,
    double Score = 0,
    string Marker = "",
    bool UsedRecentValidation = false)
{
    public bool IsTds => State == TdsTargetState.TdsDetected;
}

/// <summary>
/// Separates "a Roblox process exists" from "Tower Defense Simulator is visibly
/// running in that process." Process detection is only the candidate-selection
/// step; a TDS-specific screen marker is required before automation can begin.
/// </summary>
public sealed class TdsGameDetector
{
    private static readonly TimeSpan StatusGrace = TimeSpan.FromSeconds(8);
    private readonly VisionService _vision;
    private readonly ProfileStore _store;
    private readonly MacroProfile _probeProfile = new() { Name = "TDS detector" };
    private readonly IReadOnlyList<VisionTemplate> _markers;
    private IntPtr _lastValidatedWindow;
    private DateTime _lastValidatedUtc;
    private TdsDetectionResult? _lastValidated;

    public TdsGameDetector(VisionService vision, ProfileStore store, BuiltInAssetStore assets)
    {
        _vision = vision;
        _store = store;
        _markers =
        [
            assets.Ui("tds_players_label", .78),
            assets.Ui("ready", .80),
            assets.Ui("mode_hardcore", .80)
        ];
    }

    public TdsDetectionResult Detect(bool allowRecentValidation = true)
    {
        if (!NativeMethods.TryGetRobloxClient(out var window, out var client))
        {
            _lastValidatedWindow = IntPtr.Zero;
            _lastValidated = null;
            return new TdsDetectionResult(TdsTargetState.NotRunning, Rectangle.Empty);
        }

        var bestScore = 0d;
        var bestMarker = "";
        foreach (var marker in _markers)
        {
            VisionMatch match;
            try
            {
                match = _vision.Find(_probeProfile, marker, _store);
            }
            catch
            {
                continue;
            }
            if (match.Score > bestScore)
            {
                bestScore = match.Score;
                bestMarker = marker.Name;
            }
            if (!match.Found) continue;

            var result = new TdsDetectionResult(TdsTargetState.TdsDetected, client,
                match.Score, marker.Name);
            _lastValidatedWindow = window;
            _lastValidatedUtc = DateTime.UtcNow;
            _lastValidated = result;
            return result;
        }

        if (allowRecentValidation && _lastValidatedWindow == window && _lastValidated is not null &&
            DateTime.UtcNow - _lastValidatedUtc <= StatusGrace)
        {
            return _lastValidated with
            {
                ClientBounds = client,
                UsedRecentValidation = true
            };
        }

        return new TdsDetectionResult(TdsTargetState.RobloxOnly, client, bestScore, bestMarker);
    }

    public TdsDetectionResult DetectForAutomation(bool focusWindow)
    {
        if (!NativeMethods.TryGetRobloxClient(out _, out _))
            return new TdsDetectionResult(TdsTargetState.NotRunning, Rectangle.Empty);
        if (focusWindow)
        {
            NativeMethods.FocusRoblox();
            Thread.Sleep(180);
        }
        return Detect(allowRecentValidation: false);
    }
}
