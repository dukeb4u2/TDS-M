using System.Text.Json.Serialization;

namespace TDSMacroStudio;

public enum MacroPhase
{
    Lobby,
    MapRoute,
    Align,
    Match,
    LossRecovery
}

public enum MacroActionKind
{
    MouseMove,
    MouseDown,
    MouseUp,
    MouseWheel,
    KeyDown,
    KeyUp,
    WaitForImage,
    ClickImage,
    MoveUntilImage,
    Note
}

public enum TerminalState
{
    None,
    Win,
    Loss
}

public sealed class MacroAction
{
    public int DelayMs { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public MacroActionKind Kind { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public int ScreenX { get; set; }
    public int ScreenY { get; set; }
    public int MouseButton { get; set; }
    public int WheelDelta { get; set; }
    public int VirtualKey { get; set; }
    public string? TemplateId { get; set; }
    public int TimeoutMs { get; set; } = 30_000;
    public double Confidence { get; set; } = 0.86;
    public int PulseMs { get; set; } = 180;
    public string? Comment { get; set; }

    [JsonIgnore]
    public string Summary => Kind switch
    {
        MacroActionKind.MouseMove => $"Move ({X:P1}, {Y:P1})",
        MacroActionKind.MouseDown => $"Mouse {MouseButton} down",
        MacroActionKind.MouseUp => $"Mouse {MouseButton} up",
        MacroActionKind.MouseWheel => $"Wheel {WheelDelta}",
        MacroActionKind.KeyDown => $"Key 0x{VirtualKey:X2} down",
        MacroActionKind.KeyUp => $"Key 0x{VirtualKey:X2} up",
        MacroActionKind.WaitForImage => $"Wait: {TemplateId}",
        MacroActionKind.ClickImage => $"Find + click: {TemplateId}",
        MacroActionKind.MoveUntilImage => $"Hold {(Keys)VirtualKey} until {TemplateId}",
        _ => Comment ?? "Note"
    };
}

public sealed class VisionTemplate
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Template";
    public string FileName { get; set; } = "";
    public double Confidence { get; set; } = 0.86;
    public double? RegionX { get; set; }
    public double? RegionY { get; set; }
    public double? RegionWidth { get; set; }
    public double? RegionHeight { get; set; }
    public int? ReferenceClientWidth { get; set; }
    public int? ReferenceClientHeight { get; set; }

    [JsonIgnore]
    public string Display => $"{Name}  ({Confidence:P0})";
}

public sealed class MacroProfile
{
    public int SchemaVersion { get; set; } = 1;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New TDS Macro";
    public string GameMode { get; set; } = "Survival";
    public string Difficulty { get; set; } = "Frost";
    public string SpecialMode { get; set; } = "Badlands II";
    public string SquadSize { get; set; } = "Solo";
    public string MapName { get; set; } = "";
    public string MapDifficulty { get; set; } = "";
    public string StrategyOutcome { get; set; } = "Win";
    public bool UseSmartLobby { get; set; } = true;
    public bool UseVipOverride { get; set; } = true;
    public bool UseGlassModifier { get; set; }
    public bool UseCommittedModifier { get; set; }
    public bool UseLimitationModifier { get; set; }
    public int TeleportWaitMs { get; set; } = 8_000;
    public bool Continuous { get; set; } = true;
    public bool AlwaysOnTop { get; set; } = true;
    public bool FocusRoblox { get; set; } = true;
    public int MaxCycles { get; set; }
    public int EndStateTimeoutMs { get; set; } = 7_200_000;
    public int VisionPollMs { get; set; } = 350;
    public bool LossReplaysMatchOnly { get; set; } = true;
    public string? WinTemplateId { get; set; }
    public string? LossTemplateId { get; set; }
    public Dictionary<MacroPhase, List<MacroAction>> Phases { get; set; } = NewPhases();
    public List<VisionTemplate> Templates { get; set; } = [];

    public static Dictionary<MacroPhase, List<MacroAction>> NewPhases() =>
        Enum.GetValues<MacroPhase>().ToDictionary(p => p, _ => new List<MacroAction>());

    public void Normalize()
    {
        Phases ??= NewPhases();
        foreach (var phase in Enum.GetValues<MacroPhase>())
            Phases.TryAdd(phase, []);
        Templates ??= [];
        VisionPollMs = Math.Clamp(VisionPollMs, 100, 5_000);
        EndStateTimeoutMs = Math.Clamp(EndStateTimeoutMs, 1_000, 24 * 60 * 60 * 1000);
        TeleportWaitMs = Math.Clamp(TeleportWaitMs, 1_000, 120_000);
    }

    public override string ToString() => Name;
}
