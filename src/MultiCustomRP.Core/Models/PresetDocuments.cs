using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MultiCustomRP.Core.Models;

/// <summary>
/// Multi-slot preset file (.cmrp). Shape matches the old JavaScriptSerializer output.
/// Unknown JSON properties are kept in <see cref="ExtensionData"/>.
/// </summary>
[Serializable]
public sealed class MultiSlotPreset
{
    public int Version { get; set; } = 1;
    public string SelectedSlotId { get; set; } = "";
    public bool? MatchDiscordListOrder { get; set; }
    public decimal? MatchListOrderDelaySeconds { get; set; }
    public StoredPresenceSlot[] Slots { get; set; } = [];

    [JsonExtensionData]
    public IDictionary<string, JToken>? ExtensionData { get; set; }
}

/// <summary>
/// Saved activities + app state on this PC (slots.json). Same shape as the old
/// multi-RP-slots.json file (Version, SelectedSlotId, LoadedPresetPath, Slots).
/// </summary>
[Serializable]
public sealed class SlotConfig
{
    public int Version { get; set; } = 1;
    public string SelectedSlotId { get; set; } = "";
    public string LoadedPresetPath { get; set; } = "";
    public List<StoredPresenceSlot> Slots { get; set; } = [];

    [JsonExtensionData]
    public IDictionary<string, JToken>? ExtensionData { get; set; }
}
