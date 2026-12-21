using MultiCustomRP.Core.Models;
using MultiCustomRP.Core.Serialization;
using Newtonsoft.Json;

namespace MultiCustomRP.Core.Storage;

/// <summary>Loads and saves app settings (settings.json).</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerSettings FileSettings = JsonSerialization.CreateFileSettings();
    private readonly AppPaths _paths;

    public SettingsStore(AppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _paths = paths;
    }

    public string FilePath => _paths.SettingsFile;
    public bool Exists => File.Exists(FilePath);

    /// <summary>Returns saved settings, or defaults when the file is missing or unreadable.</summary>
    public AppSettings Load(out string? error)
    {
        error = null;

        if (!File.Exists(FilePath))
            return new AppSettings();

        if (TryLoad(out var settings, out error) && settings is not null)
            return settings;

        return new AppSettings();
    }

    public AppSettings Load() => Load(out _);

    public bool TryLoad(out AppSettings? settings, out string? error)
    {
        settings = null;
        error = null;

        try
        {
            string json = AtomicFile.ReadAllTextShared(FilePath);
            settings = JsonConvert.DeserializeObject<AppSettings>(json, FileSettings);
            if (settings is null)
            {
                error = "The settings file is empty.";
                return false;
            }

            settings.Normalize();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            error = ex.Message;
            return false;
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Normalize();
        AtomicFile.WriteAllText(FilePath, JsonConvert.SerializeObject(settings, FileSettings));
    }
}
