using MultiCustomRP.Core.Models;

namespace MultiCustomRP.Core.Storage;

public enum PresetFormat
{
    Cmrp,
    Crp,
}

/// <summary>One entry point for both preset formats, chosen by file extension.</summary>
public static class PresetFile
{
    public static PresetFormat DetectFormat(string path)
    {
        string extension = Path.GetExtension(path ?? "");
        if (extension.Equals(CmrpFormat.Extension, StringComparison.OrdinalIgnoreCase))
            return PresetFormat.Cmrp;
        if (extension.Equals(CrpFormat.Extension, StringComparison.OrdinalIgnoreCase))
            return PresetFormat.Crp;

        throw new PresetFormatException($"Unsupported preset file extension '{extension}'. Use .cmrp or .crp.");
    }

    public static MultiSlotPreset LoadCmrp(string path) => CmrpFormat.Load(path);
    public static void SaveCmrp(string path, MultiSlotPreset preset) => CmrpFormat.Save(path, preset);
    public static CrpPreset LoadCrp(string path) => CrpFormat.Load(path);
    public static void SaveCrp(string path, CrpPreset preset) => CrpFormat.Save(path, preset);

    /// <summary>
    /// Loads the activities chart from a preset file.
    /// A .cmrp file gives all its slots; a .crp file gives one activity.
    /// </summary>
    public static IReadOnlyList<ActivitySlot> LoadChart(string path, int defaultPipe = -1)
    {
        return DetectFormat(path) switch
        {
            PresetFormat.Cmrp => LoadCmrpChart(CmrpFormat.Load(path)),
            _ => [CrpFormat.Load(path).ToActivitySlot(defaultPipe)],
        };
    }

    public static IReadOnlyList<ActivitySlot> LoadCmrpChart(MultiSlotPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);

        var slots = (preset.Slots ?? [])
            .Where(s => s is not null)
            .Select(s => s.ToActivitySlot())
            .ToList();

        if (slots.Count == 0)
            throw new PresetFormatException("The preset contains no activities.");

        return slots;
    }

    /// <summary>
    /// Saves the given activities as a .cmrp chart or (one activity only) as a .crp file.
    /// </summary>
    public static void SaveChart(
        string path,
        IReadOnlyList<ActivitySlot> slots,
        string? selectedSlotId = null,
        bool? matchDiscordListOrder = null,
        decimal? matchListOrderDelaySeconds = null)
    {
        ArgumentNullException.ThrowIfNull(slots);

        if (slots.Count == 0)
            throw new ArgumentException("At least one activity is required.", nameof(slots));

        PresetFormat format = DetectFormat(path);
        if (format == PresetFormat.Crp)
        {
            if (slots.Count != 1)
                throw new ArgumentException("A .crp file holds only one activity. Save as .cmrp for several activities.", nameof(slots));

            SaveCrp(path, CrpPreset.FromActivitySlot(slots[0]));
            return;
        }

        string selected = selectedSlotId ?? "";
        if (selected.Length == 0 || !slots.Any(s => s.SlotId == selected))
            selected = slots[0].SlotId;

        var preset = new MultiSlotPreset
        {
            Version = 1,
            SelectedSlotId = selected,
            MatchDiscordListOrder = matchDiscordListOrder,
            MatchListOrderDelaySeconds = matchListOrderDelaySeconds,
            Slots = slots.Select(StoredPresenceSlot.FromActivitySlot).ToArray(),
        };

        SaveCmrp(path, preset);
    }
}
