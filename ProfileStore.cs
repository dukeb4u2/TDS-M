using System.Text.Json;
using System.Text.Json.Serialization;

namespace TDSMacroStudio;

public sealed class ProfileStore
{
    private readonly JsonSerializerOptions _json = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string RootDirectory { get; }
    public string ProfilesDirectory => Path.Combine(RootDirectory, "profiles");
    public string TemplatesDirectory => Path.Combine(RootDirectory, "templates");
    public string LogsDirectory => Path.Combine(RootDirectory, "logs");

    public ProfileStore(string? rootDirectory = null)
    {
        RootDirectory = rootDirectory ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TDSMacroStudio");
        Directory.CreateDirectory(ProfilesDirectory);
        Directory.CreateDirectory(TemplatesDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }

    public IReadOnlyList<MacroProfile> LoadAll()
    {
        var result = new List<MacroProfile>();
        foreach (var file in Directory.EnumerateFiles(ProfilesDirectory, "*.json"))
        {
            try
            {
                var profile = JsonSerializer.Deserialize<MacroProfile>(File.ReadAllText(file), _json);
                if (profile is null) continue;
                profile.Normalize();
                result.Add(profile);
            }
            catch
            {
                // A damaged profile should not prevent all other profiles from loading.
            }
        }
        return result.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public void Save(MacroProfile profile)
    {
        profile.Normalize();
        var path = GetProfilePath(profile);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(profile, _json));
        File.Move(temp, path, true);
    }

    public void Delete(MacroProfile profile)
    {
        var path = GetProfilePath(profile);
        if (File.Exists(path)) File.Delete(path);
    }

    public string SaveTemplate(MacroProfile profile, string templateId, Bitmap bitmap)
    {
        var directory = Path.Combine(TemplatesDirectory, profile.Id);
        Directory.CreateDirectory(directory);
        var fileName = $"{templateId}.png";
        bitmap.Save(Path.Combine(directory, fileName), System.Drawing.Imaging.ImageFormat.Png);
        return fileName;
    }

    public string ResolveTemplatePath(MacroProfile profile, VisionTemplate template) =>
        Path.IsPathRooted(template.FileName)
            ? template.FileName
            : Path.Combine(TemplatesDirectory, profile.Id, template.FileName);

    public string GetProfilePath(MacroProfile profile) =>
        Path.Combine(ProfilesDirectory, $"{profile.Id}.json");

    public string ExportProfile(MacroProfile profile, string destinationZip)
    {
        Save(profile);
        var staging = Path.Combine(Path.GetTempPath(), "TDSMacroStudio", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        File.Copy(GetProfilePath(profile), Path.Combine(staging, "profile.json"));
        var sourceTemplates = Path.Combine(TemplatesDirectory, profile.Id);
        if (Directory.Exists(sourceTemplates))
        {
            var destinationTemplates = Path.Combine(staging, "templates");
            Directory.CreateDirectory(destinationTemplates);
            foreach (var file in Directory.EnumerateFiles(sourceTemplates))
                File.Copy(file, Path.Combine(destinationTemplates, Path.GetFileName(file)));
        }
        if (File.Exists(destinationZip)) File.Delete(destinationZip);
        System.IO.Compression.ZipFile.CreateFromDirectory(staging, destinationZip);
        Directory.Delete(staging, true);
        return destinationZip;
    }

    public MacroProfile ImportProfile(string sourceZip)
    {
        var staging = Path.Combine(Path.GetTempPath(), "TDSMacroStudio", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            System.IO.Compression.ZipFile.ExtractToDirectory(sourceZip, staging);
            var profileFile = Path.Combine(staging, "profile.json");
            if (!File.Exists(profileFile))
                throw new InvalidDataException("The macro package does not contain profile.json.");
            var profile = JsonSerializer.Deserialize<MacroProfile>(File.ReadAllText(profileFile), _json) ??
                throw new InvalidDataException("The macro profile is invalid.");
            profile.Normalize();
            profile.Id = Guid.NewGuid().ToString("N");
            profile.Name += " (Imported)";
            var sourceTemplates = Path.Combine(staging, "templates");
            if (Directory.Exists(sourceTemplates))
            {
                var destinationTemplates = Path.Combine(TemplatesDirectory, profile.Id);
                Directory.CreateDirectory(destinationTemplates);
                foreach (var file in Directory.EnumerateFiles(sourceTemplates))
                    File.Copy(file, Path.Combine(destinationTemplates, Path.GetFileName(file)), true);
            }
            Save(profile);
            return profile;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }
}
