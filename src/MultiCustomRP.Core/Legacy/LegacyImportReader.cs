using System.Xml.Linq;
using MultiCustomRP.Core.Models;
using MultiCustomRP.Core.Serialization;
using MultiCustomRP.Core.Storage;

namespace MultiCustomRP.Core.Legacy;

/// <summary>
/// Reads settings and activities saved by the old CustomRP / Multi-CustomRP app.
/// All files are opened with read-only, shared access. No file is created, changed or deleted.
///
/// Search order (same as the old app):
///   1. multi-RP-slots.json next to the old user.config
///      (%LOCALAPPDATA%\maximmax42\CustomRP.exe_Url_*\*\)
///   2. %LOCALAPPDATA%\CustomRP\presence-slots.json
///   3. presence-slots.json in the given old program folder (optional)
///   4. one activity built from the old user.config fields
/// </summary>
public sealed class LegacyImportReader
{
    private const string LegacyVendorFolder = "maximmax42";
    private const string OldSlotsFileName = "multi-RP-slots.json";
    private const string OldLegacySlotsFileName = "presence-slots.json";

    private readonly string _localAppData;
    private readonly string? _oldProgramDirectory;

    public LegacyImportReader(string? localAppData = null, string? oldProgramDirectory = null)
    {
        _localAppData = string.IsNullOrWhiteSpace(localAppData)
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : localAppData;
        _oldProgramDirectory = oldProgramDirectory;
    }

    public LegacyImportData Read()
    {
        var notes = new List<string>();

        string? userConfigPath = FindUserConfig(notes);
        var raw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (userConfigPath is not null)
            raw = ReadUserConfig(userConfigPath, notes);

        AppSettings settings = MapSettings(raw);
        string? slotsPath = FindSlotsFile(userConfigPath, notes);

        List<ActivitySlot> slots = [];
        string selectedSlotId = "";
        string loadedPresetPath = "";
        bool hasActivityData = false;

        if (slotsPath is not null)
        {
            if (SlotStore.TryLoadFile(slotsPath, out SlotConfig? config, out string? error) && config is not null)
            {
                slots = SlotStore.ToActivitySlots(config);
                selectedSlotId = config.SelectedSlotId ?? "";
                loadedPresetPath = config.LoadedPresetPath ?? "";

                if (slots.Count > 0)
                {
                    hasActivityData = true;

                    // Old app backfilled the first slot's empty Application ID from user.config.
                    if (!string.IsNullOrWhiteSpace(Get(raw, "id")) && string.IsNullOrWhiteSpace(slots[0].ApplicationId))
                    {
                        slots[0].ApplicationId = Get(raw, "id").Trim();
                        notes.Add("First activity had no Application ID; used the one from user.config.");
                    }

                    notes.Add($"Loaded {slots.Count} saved activity(ies) from {slotsPath}.");
                }
            }
            else
            {
                notes.Add($"Could not read {slotsPath}: {error ?? "unknown error"}. Tried the next source.");
                slotsPath = null;
            }
        }

        if (!hasActivityData && HasLegacyPresenceFields(raw))
        {
            ActivitySlot slot = BuildSlotFromSettings(raw, settings);
            slots.Add(slot);
            selectedSlotId = slot.SlotId;
            hasActivityData = true;
            notes.Add("Built one activity from the old user.config fields.");
        }

        if (!hasActivityData)
            notes.Add("No saved activities were found in the old app data.");

        return new LegacyImportData
        {
            RawSettings = raw,
            Settings = settings,
            Slots = slots,
            UserConfigPath = userConfigPath,
            SlotsFilePath = slotsPath,
            SelectedSlotId = selectedSlotId,
            LoadedPresetPath = loadedPresetPath,
            HasLegacyActivityData = hasActivityData,
            HasLegacySettings = userConfigPath is not null,
            Notes = notes,
        };
    }

    private string? FindUserConfig(List<string> notes)
    {
        try
        {
            string vendorDirectory = Path.Combine(_localAppData, LegacyVendorFolder);
            if (!Directory.Exists(vendorDirectory))
                return null;

            var candidates = Directory.EnumerateFiles(vendorDirectory, "user.config", SearchOption.AllDirectories)
                .Where(p => p.Contains("CustomRP.exe_Url_", StringComparison.OrdinalIgnoreCase))
                .Select(p => new FileInfo(p))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .ToList();

            if (candidates.Count == 0)
                return null;

            if (candidates.Count > 1)
                notes.Add($"Found {candidates.Count} old user.config files; using the most recent one.");

            return candidates[0].FullName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            notes.Add($"Could not search the old settings folder: {ex.Message}");
            return null;
        }
    }

    private string? FindSlotsFile(string? userConfigPath, List<string> notes)
    {
        var candidates = new List<string>();

        if (userConfigPath is not null)
        {
            string? configDirectory = Path.GetDirectoryName(userConfigPath);
            if (!string.IsNullOrEmpty(configDirectory))
                candidates.Add(Path.Combine(configDirectory, OldSlotsFileName));
        }
        else
        {
            // No user.config on this PC: still look for a slots file inside the old vendor folder.
            try
            {
                string vendorDirectory = Path.Combine(_localAppData, LegacyVendorFolder);
                if (Directory.Exists(vendorDirectory))
                {
                    candidates.AddRange(Directory
                        .EnumerateFiles(vendorDirectory, OldSlotsFileName, SearchOption.AllDirectories)
                        .OrderByDescending(File.GetLastWriteTimeUtc));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                notes.Add($"Could not search {OldSlotsFileName}: {ex.Message}");
            }
        }

        candidates.Add(Path.Combine(_localAppData, "CustomRP", OldLegacySlotsFileName));
        if (!string.IsNullOrWhiteSpace(_oldProgramDirectory))
            candidates.Add(Path.Combine(_oldProgramDirectory, OldLegacySlotsFileName));

        return candidates.FirstOrDefault(File.Exists);
    }

    private static Dictionary<string, string> ReadUserConfig(string path, List<string> notes)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            string xml = AtomicFile.ReadAllTextShared(path);
            XDocument document = XDocument.Parse(xml, LoadOptions.None);

            foreach (XElement section in document.Descendants().Where(e => e.Name.LocalName == "userSettings"))
            {
                foreach (XElement setting in section.Descendants().Where(e => e.Name.LocalName == "setting"))
                {
                    string? name = setting.Attribute("name")?.Value;
                    if (string.IsNullOrWhiteSpace(name))
                        continue;

                    string? value = setting.Elements().FirstOrDefault(e => e.Name.LocalName == "value")?.Value;
                    result[name] = value ?? "";
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            notes.Add($"Could not read the old user.config: {ex.Message}");
        }

        return result;
    }

    private static AppSettings MapSettings(IReadOnlyDictionary<string, string> raw)
    {
        var settings = new AppSettings
        {
            DarkMode = GetBool(raw, "darkMode", true),
            StartMinimized = GetBool(raw, "startMinimized", false),
            RunOnStartup = GetBool(raw, "runOnStartup", true),
            Autoconnect = GetBool(raw, "autoconnect", true),
            WasConnected = GetBool(raw, "wasConnected", false),
            Pipe = GetInt(raw, "pipe", -1),
            MultiSlotRpcMode = GetInt(raw, "multiSlotRpcMode", (int)RpcMode.Multi),
            MatchDiscordListOrder = GetBool(raw, "matchDiscordListOrder", false),
            MatchListOrderDelaySeconds = GetDecimal(raw, "matchListOrderDelaySeconds", 12m),
            AlternatingPresetsEnabled = GetBool(raw, "alternatingPresetsEnabled", false),
            AlternatingPresetsFolder = Get(raw, "alternatingPresetsFolder"),
            AlternatingPresetsUseCmrp = GetBool(raw, "alternatingPresetsUseCmrp", true),
            AlternatingPresetsIntervalMinutes = GetDecimal(raw, "alternatingPresetsIntervalMinutes", 5m),
            AlternatingPresetsIntervalSeconds = GetDecimal(raw, "alternatingPresetsIntervalSeconds", 0m),
            CyclingPresetsMode = GetInt(raw, "cyclingPresetsMode", 1),
        };

        string oldLanguage = Get(raw, "language");
        settings.Language = string.Equals(oldLanguage, "auto", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(oldLanguage)
            ? AppSettings.DefaultLanguage()
            : AppSettings.NormalizeLanguage(oldLanguage);

        settings.Normalize();
        return settings;
    }

    private static bool HasLegacyPresenceFields(IReadOnlyDictionary<string, string> raw)
    {
        if (!string.IsNullOrWhiteSpace(Get(raw, "id")))
            return true;

        string[] contentFields =
        [
            "name", "details", "detailsURL", "state", "stateURL",
            "largeKey", "largeText", "largeURL", "smallKey", "smallText", "smallURL",
            "button1Text", "button1URL", "button2Text", "button2URL",
        ];

        return contentFields.Any(field => !string.IsNullOrWhiteSpace(Get(raw, field)));
    }

    private static ActivitySlot BuildSlotFromSettings(IReadOnlyDictionary<string, string> raw, AppSettings settings)
    {
        var stored = StoredPresenceSlot.FromLegacySettings(
            Get(raw, "id"), Get(raw, "type"), Get(raw, "display"), Get(raw, "name"),
            Get(raw, "details"), Get(raw, "detailsURL"), Get(raw, "state"), Get(raw, "stateURL"),
            Get(raw, "partySize"), Get(raw, "partyMax"), Get(raw, "timestamps"),
            Get(raw, "customTimestamp"), Get(raw, "customTimestampEndEnabled"), Get(raw, "customTimestampEnd"),
            Get(raw, "largeKey"), Get(raw, "largeText"), Get(raw, "largeURL"),
            Get(raw, "smallKey"), Get(raw, "smallText"), Get(raw, "smallURL"),
            Get(raw, "button1Text"), Get(raw, "button1URL"), Get(raw, "button2Text"), Get(raw, "button2URL"),
            settings.Pipe.ToString(System.Globalization.CultureInfo.InvariantCulture));

        ActivitySlot slot = stored.ToActivitySlot();
        slot.Label = string.IsNullOrWhiteSpace(slot.Name) ? "Activity 1" : slot.Name;
        slot.Pipe = settings.Pipe;
        slot.Enabled = true;
        return slot;
    }

    private static string Get(IReadOnlyDictionary<string, string> raw, string key) =>
        raw.TryGetValue(key, out string? value) ? value ?? "" : "";

    private static bool GetBool(IReadOnlyDictionary<string, string> raw, string key, bool fallback)
    {
        string text = Get(raw, key);
        return bool.TryParse(text, out bool value) ? value : fallback;
    }

    private static int GetInt(IReadOnlyDictionary<string, string> raw, string key, int fallback)
    {
        string text = Get(raw, key);
        if (int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int intValue))
            return intValue;
        if (decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out decimal decValue))
            return (int)decValue;
        return fallback;
    }

    private static decimal GetDecimal(IReadOnlyDictionary<string, string> raw, string key, decimal fallback)
    {
        string text = Get(raw, key);
        return decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out decimal value)
            ? value
            : fallback;
    }
}
