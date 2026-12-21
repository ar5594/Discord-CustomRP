using MultiCustomRP.Core.Models;
using MultiCustomRP.Core.Serialization;
using Newtonsoft.Json;

namespace MultiCustomRP.Core.Storage;

/// <summary>
/// Loads and saves the saved activities file (slots.json). The shape is the same as the
/// old multi-RP-slots.json, so old files load directly and unknown fields are preserved.
/// </summary>
public sealed class SlotStore
{
    private static readonly JsonSerializerSettings FileSettings = JsonSerialization.CreateFileSettings();
    private readonly AppPaths _paths;

    public SlotStore(AppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _paths = paths;
    }

    public string FilePath => _paths.SlotsFile;
    public bool Exists => File.Exists(FilePath);

    public bool TryLoad(out SlotConfig? config, out string? error)
    {
        config = null;
        error = null;

        if (!File.Exists(FilePath))
            return false;

        if (!TryLoadFile(FilePath, out config, out error))
            return false;

        config!.SelectedSlotId ??= "";
        config.LoadedPresetPath ??= "";
        config.Slots ??= [];
        return true;
    }

    public SlotConfig? Load() => TryLoad(out var config, out _) ? config : null;

    public static bool TryLoadFile(string path, out SlotConfig? config, out string? error)
    {
        config = null;
        error = null;

        try
        {
            string json = AtomicFile.ReadAllTextShared(path);
            config = JsonConvert.DeserializeObject<SlotConfig>(json, FileSettings);
            if (config is null)
            {
                error = "The activities file is empty.";
                return false;
            }

            config.SelectedSlotId ??= "";
            config.LoadedPresetPath ??= "";
            config.Slots ??= [];
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            error = ex.Message;
            return false;
        }
    }

    public void Save(SlotConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        config.Version = config.Version > 0 ? config.Version : 1;
        config.SelectedSlotId ??= "";
        config.LoadedPresetPath ??= "";
        config.Slots ??= [];

        AtomicFile.WriteAllText(FilePath, JsonConvert.SerializeObject(config, FileSettings));
    }

    public static SlotConfig CreateConfig(IEnumerable<ActivitySlot> slots, string? selectedSlotId, string? loadedPresetPath = null)
    {
        ArgumentNullException.ThrowIfNull(slots);

        return new SlotConfig
        {
            Version = 1,
            SelectedSlotId = selectedSlotId ?? "",
            LoadedPresetPath = loadedPresetPath ?? "",
            Slots = slots.Select(StoredPresenceSlot.FromActivitySlot).ToList(),
        };
    }

    public void SaveSlots(IEnumerable<ActivitySlot> slots, string? selectedSlotId, string? loadedPresetPath = null) =>
        Save(CreateConfig(slots, selectedSlotId, loadedPresetPath));

    /// <summary>Returns the activities from a loaded config as editable slots.</summary>
    public static List<ActivitySlot> ToActivitySlots(SlotConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return (config.Slots ?? []).Where(s => s is not null).Select(s => s.ToActivitySlot()).ToList();
    }
}
