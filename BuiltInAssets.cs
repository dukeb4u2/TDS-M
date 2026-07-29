using System.Reflection;
using System.Text.Json;

namespace TDSMacroStudio;

public sealed class MapDefinition
{
    public string Name { get; set; } = "";
    public string Difficulty { get; set; } = "";
    public string Asset { get; set; } = "";
    public string? WikiIcon { get; set; }
    public override string ToString() => $"{Name}  [{Difficulty}]";
}

public sealed class MapCatalog
{
    public int ReferenceClientWidth { get; set; } = 1920;
    public int ReferenceClientHeight { get; set; } = 1057;
    public List<MapDefinition> RegularMaps { get; set; } = [];
    public List<MapDefinition> HardcoreMaps { get; set; } = [];
}

public sealed class BuiltInAssetStore
{
    private const string AssetVersion = "0.3";
    private readonly string _root;
    private readonly Dictionary<string, (double X, double Y, double W, double H)> _regions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["tds_players_label"] = (.78, .03, .20, .15),
            ["play"] = (.38, .72, .24, .24),
            ["mode_hardcore"] = (.16, .27, .19, .22),
            ["mode_survival"] = (.40, .27, .18, .22),
            ["mode_special"] = (.52, .27, .20, .22),
            ["difficulty_hardcore"] = (.34, .27, .20, .22),
            ["difficulty_easy"] = (.10, .27, .18, .22),
            ["difficulty_casual"] = (.23, .27, .17, .22),
            ["difficulty_intermediate"] = (.35, .27, .19, .22),
            ["difficulty_molten"] = (.48, .27, .18, .22),
            ["difficulty_fallen"] = (.60, .27, .18, .22),
            ["difficulty_frost"] = (.72, .27, .16, .22),
            ["squad_solo"] = (.27, .34, .25, .24),
            ["squad_duo"] = (.48, .34, .25, .24),
            ["squad_trio"] = (.27, .52, .25, .24),
            ["squad_quad"] = (.48, .52, .25, .24),
            ["special_badlands"] = (.29, .38, .18, .28),
            ["special_polluted"] = (.41, .38, .18, .28),
            ["special_pizza"] = (.53, .38, .18, .28),
            ["vip_computer_survival"] = (.48, .08, .34, .58),
            ["vip_computer_hardcore"] = (.48, .08, .34, .58),
            ["override_e_prompt"] = (.38, .25, .25, .40),
            ["override_popup"] = (.33, .16, .35, .20),
            ["filter_all"] = (.33, .19, .12, .16),
            ["filter_easy"] = (.37, .19, .10, .16),
            ["filter_normal"] = (.40, .19, .10, .16),
            ["filter_hard"] = (.44, .19, .10, .16),
            ["filter_insane"] = (.47, .19, .10, .16),
            ["modifiers_button"] = (0, .80, .12, .20),
            ["modifier_glass"] = (.40, .25, .13, .20),
            ["modifier_committed"] = (.34, .36, .13, .20),
            ["modifier_limitation"] = (.51, .25, .13, .20),
            ["vote_modifiers"] = (.48, .78, .20, .16),
            ["ready"] = (.39, .75, .23, .18)
        };

    public string RootDirectory => _root;
    public MapCatalog Maps { get; }

    public BuiltInAssetStore(string? rootDirectory = null)
    {
        var appRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TDSMacroStudio");
        _root = rootDirectory ?? Path.Combine(appRoot, "builtins", AssetVersion);
        ExtractResources();
        var catalogPath = Path.Combine(_root, "maps.json");
        Maps = JsonSerializer.Deserialize<MapCatalog>(File.ReadAllText(catalogPath),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new MapCatalog();
    }

    public VisionTemplate Ui(string id, double confidence = 0.78)
    {
        var region = _regions.TryGetValue(id, out var configured)
            ? configured
            : (X: 0d, Y: 0d, W: 1d, H: 1d);
        return new VisionTemplate
        {
            Id = "builtin_" + id,
            Name = id.Replace('_', ' '),
            FileName = Path.Combine(_root, "ui", id + ".png"),
            Confidence = confidence,
            RegionX = region.X,
            RegionY = region.Y,
            RegionWidth = region.W,
            RegionHeight = region.H,
            ReferenceClientWidth = Maps.ReferenceClientWidth,
            ReferenceClientHeight = Maps.ReferenceClientHeight
        };
    }

    public VisionTemplate Map(MapDefinition map, bool hardcore, double confidence = 0.70)
    {
        var relative = map.Asset.Replace('/', Path.DirectorySeparatorChar);
        return new VisionTemplate
        {
            Id = "builtin_map_" + map.Name,
            Name = map.Name,
            FileName = Path.Combine(_root, relative),
            Confidence = confidence,
            RegionX = .32,
            RegionY = .23,
            RegionWidth = .38,
            RegionHeight = .52,
            ReferenceClientWidth = Maps.ReferenceClientWidth,
            ReferenceClientHeight = Maps.ReferenceClientHeight
        };
    }

    public MapDefinition? FindMap(MacroProfile profile)
    {
        var maps = profile.GameMode.Equals("Hardcore", StringComparison.OrdinalIgnoreCase)
            ? Maps.HardcoreMaps
            : Maps.RegularMaps;
        return maps.FirstOrDefault(m => m.Name.Equals(profile.MapName, StringComparison.OrdinalIgnoreCase));
    }

    public static double RewardScale(string difficulty) => difficulty.ToLowerInvariant() switch
    {
        "veryeasy" or "very easy" => .5,
        "easy" => .85,
        "hard" => 1.25,
        "insane" => 1.5,
        _ => 1
    };

    private void ExtractResources()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resourcePrefix = assembly.GetName().Name + ".Assets.BuiltIn.";
        var marker = Path.Combine(_root, ".complete");
        if (File.Exists(marker) && File.ReadAllText(marker) == assembly.GetName().Version?.ToString())
            return;

        if (Directory.Exists(_root)) Directory.Delete(_root, true);
        Directory.CreateDirectory(_root);
        foreach (var resource in assembly.GetManifestResourceNames().Where(n => n.StartsWith(resourcePrefix)))
        {
            var suffix = resource[resourcePrefix.Length..];
            string relative;
            if (suffix.Equals("maps.json", StringComparison.OrdinalIgnoreCase))
                relative = "maps.json";
            else if (suffix.StartsWith("ui.", StringComparison.OrdinalIgnoreCase))
                relative = Path.Combine("ui", suffix[3..]);
            else if (suffix.StartsWith("maps.", StringComparison.OrdinalIgnoreCase))
                relative = Path.Combine("maps", suffix[5..]);
            else
                relative = suffix;
            var destination = Path.Combine(_root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var source = assembly.GetManifestResourceStream(resource) ??
                throw new InvalidOperationException($"Missing embedded resource {resource}.");
            using var target = File.Create(destination);
            source.CopyTo(target);
        }
        File.WriteAllText(marker, assembly.GetName().Version?.ToString() ?? AssetVersion);
    }
}
