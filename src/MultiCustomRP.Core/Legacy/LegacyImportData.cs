using MultiCustomRP.Core.Models;

namespace MultiCustomRP.Core.Legacy;

/// <summary>
/// Read-only result of the old CustomRP / Multi-CustomRP data found on this PC.
/// Nothing here is written back to the old app's files.
/// </summary>
public sealed class LegacyImportData
{
    /// <summary>All key/value pairs found in the old user.config, as text.</summary>
    public IReadOnlyDictionary<string, string> RawSettings { get; init; } = new Dictionary<string, string>();

    /// <summary>App settings mapped to the new model (with old limits applied).</summary>
    public AppSettings Settings { get; init; } = new();

    /// <summary>Saved activities from the old slots file, or one activity built from user.config.</summary>
    public IReadOnlyList<ActivitySlot> Slots { get; init; } = [];

    /// <summary>Path of the old user.config that was read, if any.</summary>
    public string? UserConfigPath { get; init; }

    /// <summary>Path of the old slots file (multi-RP-slots.json or presence-slots.json), if any.</summary>
    public string? SlotsFilePath { get; init; }

    public string SelectedSlotId { get; init; } = "";
    public string LoadedPresetPath { get; init; } = "";

    /// <summary>True when at least one real old activity was found (slots file or non-empty legacy preset fields).</summary>
    public bool HasLegacyActivityData { get; init; }

    /// <summary>True when an old user.config was found.</summary>
    public bool HasLegacySettings { get; init; }

    /// <summary>Readable notes about what was found or skipped.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];
}
