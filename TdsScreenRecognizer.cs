namespace TDSMacroStudio;

public enum TdsScreenState
{
    Unknown,
    MainLobby,
    GameModeSelection,
    HardcoreDifficulty,
    SurvivalDifficulty,
    SpecialModeSelection,
    SquadSelection,
    MapSelection,
    OverridePrompt,
    OverridePopup
}

public sealed record TdsScreenRecognition(
    TdsScreenState State,
    double Score,
    string Marker,
    VisionMatch Match)
{
    public bool Recognized => State != TdsScreenState.Unknown;
}

/// <summary>
/// Identifies the current TDS workflow screen from visible UI markers. The
/// ordered probes intentionally prefer the most specific/later workflow state
/// so the navigator can resume safely when it starts partway through a flow.
/// </summary>
public sealed class TdsScreenRecognizer
{
    private readonly VisionService _vision;
    private readonly ProfileStore _store;
    private readonly BuiltInAssetStore _assets;

    public TdsScreenRecognizer(VisionService vision, ProfileStore store, BuiltInAssetStore assets)
    {
        _vision = vision;
        _store = store;
        _assets = assets;
    }

    public TdsScreenRecognition Recognize(MacroProfile profile)
    {
        return RecognizeCore(profile, template => _vision.Find(profile, template, _store));
    }

    internal TdsScreenRecognition RecognizeClientBitmapForTest(MacroProfile profile, Bitmap client)
    {
        return RecognizeCore(profile, template =>
            _vision.FindInClientBitmapForTest(client, template, template.FileName));
    }

    private TdsScreenRecognition RecognizeCore(MacroProfile profile,
        Func<VisionTemplate, VisionMatch> find)
    {
        var probes = BuildProbes(profile);
        var best = new TdsScreenRecognition(TdsScreenState.Unknown, 0, "",
            new VisionMatch(false, 0, Point.Empty, Rectangle.Empty));

        foreach (var probe in probes)
        {
            VisionMatch match;
            try
            {
                match = find(probe.Template);
            }
            catch
            {
                continue;
            }

            if (match.Score > best.Score)
                best = new TdsScreenRecognition(TdsScreenState.Unknown, match.Score,
                    probe.Template.Name, match);
            if (match.Found)
                return new TdsScreenRecognition(probe.State, match.Score,
                    probe.Template.Name, match);
        }

        return best;
    }

    public bool IsMapSelectionVisible(MacroProfile profile)
    {
        var ready = _vision.Find(profile, _assets.Ui("ready", .84), _store);
        if (!ready.Found) return false;

        var computerId = profile.GameMode.Equals("Hardcore", StringComparison.OrdinalIgnoreCase)
            ? "vip_computer_hardcore"
            : "vip_computer_survival";
        var computer = _vision.Find(profile, _assets.Ui(computerId, .60), _store);

        // Ready is a stable map-selection control. The second landmark prevents
        // an unrelated green button from being accepted when its pixels happen
        // to correlate with the Ready crop.
        return computer.Found || computer.Score >= .58;
    }

    private IReadOnlyList<(TdsScreenState State, VisionTemplate Template)> BuildProbes(
        MacroProfile profile)
    {
        var difficultyId = profile.Difficulty.ToLowerInvariant() switch
        {
            "easy" => "difficulty_easy",
            "casual" => "difficulty_casual",
            "intermediate" => "difficulty_intermediate",
            "molten" => "difficulty_molten",
            "fallen" => "difficulty_fallen",
            _ => "difficulty_frost"
        };

        return
        [
            (TdsScreenState.OverridePopup, _assets.Ui("override_popup", .72)),
            (TdsScreenState.OverridePrompt, _assets.Ui("override_e_prompt", .68)),
            (TdsScreenState.MapSelection, _assets.Ui("ready", .84)),
            (TdsScreenState.SquadSelection, _assets.Ui("squad_solo", .72)),
            (TdsScreenState.SpecialModeSelection, _assets.Ui("special_badlands", .72)),
            (TdsScreenState.HardcoreDifficulty, _assets.Ui("difficulty_hardcore", .74)),
            (TdsScreenState.SurvivalDifficulty, _assets.Ui(difficultyId, .72)),
            (TdsScreenState.GameModeSelection, _assets.Ui("mode_survival", .72)),
            (TdsScreenState.MainLobby, _assets.Ui("play", .74))
        ];
    }
}
