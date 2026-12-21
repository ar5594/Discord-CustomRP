using MultiCustomRP.Core.Models;
using MultiCustomRP.Core.Serialization;
using Newtonsoft.Json;

namespace MultiCustomRP.Core.Storage;

/// <summary>
/// Reads and writes Multi-RP preset files (.cmrp, JSON).
/// Output matches the old app: PascalCase property names, compact JSON, and dates
/// as "\/Date(milliseconds)\/". Unknown properties are preserved in ExtensionData.
/// </summary>
public static class CmrpFormat
{
    public const string Extension = ".cmrp";

    private static readonly JsonSerializerSettings PresetSettings = JsonSerialization.CreatePresetSettings();

    public static string Serialize(MultiSlotPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        return JsonConvert.SerializeObject(preset, PresetSettings);
    }

    public static MultiSlotPreset Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        var preset = JsonConvert.DeserializeObject<MultiSlotPreset>(json, PresetSettings);
        if (preset is null)
            throw new PresetFormatException("The preset file is empty or not valid JSON.");

        preset.SelectedSlotId ??= "";
        preset.Slots ??= [];
        foreach (var slot in preset.Slots)
        {
            if (slot is not null)
                NormalizeStrings(slot);
        }

        return preset;
    }

    public static MultiSlotPreset Load(string path)
    {
        try
        {
            string json = AtomicFile.ReadAllTextShared(path);
            return Deserialize(json);
        }
        catch (PresetFormatException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new PresetFormatException("Failed to import preset; the file is missing, corrupted, or not properly formatted.", ex);
        }
    }

    public static void Save(string path, MultiSlotPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        AtomicFile.WriteAllText(path, Serialize(preset));
    }

    private static void NormalizeStrings(StoredPresenceSlot slot)
    {
        slot.SlotId ??= "";
        slot.Label ??= "";
        slot.ApplicationId ??= "";
        slot.Name ??= "";
        slot.Details ??= "";
        slot.DetailsUrl ??= "";
        slot.State ??= "";
        slot.StateUrl ??= "";
        slot.LargeImageKey ??= "";
        slot.LargeImageText ??= "";
        slot.LargeImageUrl ??= "";
        slot.SmallImageKey ??= "";
        slot.SmallImageText ??= "";
        slot.SmallImageUrl ??= "";
        slot.Button1Text ??= "";
        slot.Button1Url ??= "";
        slot.Button2Text ??= "";
        slot.Button2Url ??= "";
    }
}
