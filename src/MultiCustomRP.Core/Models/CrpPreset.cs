using System.Xml.Serialization;
using DiscordRPC;

namespace MultiCustomRP.Core.Models;

/// <summary>
/// Uni-RP/CustomRP single preset shape (.crp XML). Root name, field names, order and
/// EnabledSpecified behaviour match the old Preset struct so old files load and
/// new files stay readable by old builds. Unknown XML nodes are kept for lossless
/// round trips.
/// </summary>
[Serializable]
[XmlRoot("Preset")]
public struct CrpPreset
{
    public string? ID;
    public int Type;
    public int Display;
    public string? Name;
    public string? Details;
    public string? DetailsURL;
    public string? State;
    public string? StateURL;
    public int PartySize;
    public int PartyMax;
    public int Timestamps;
    public DateTime CustomTimestamp;
    public bool CustomTimestampEndEnabled;
    public DateTime CustomTimestampEnd;
    public string? LargeKey;
    public string? LargeText;
    public string? LargeURL;
    public string? SmallKey;
    public string? SmallText;
    public string? SmallURL;
    public string? Button1Text;
    public string? Button1URL;
    public string? Button2Text;
    public string? Button2URL;
    public bool Enabled;

    [XmlIgnore]
    public bool EnabledSpecified;

    [XmlAnyElement]
    public System.Xml.XmlElement[]? ExtraElements;

    [XmlAnyAttribute]
    public System.Xml.XmlAttribute[]? ExtraAttributes;

    public static CrpPreset FromActivitySlot(ActivitySlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);

        return new CrpPreset
        {
            ID = slot.ApplicationId ?? "",
            Type = slot.Type,
            Display = slot.Display,
            Name = slot.Name ?? "",
            Details = slot.Details ?? "",
            DetailsURL = slot.DetailsUrl ?? "",
            State = slot.State ?? "",
            StateURL = slot.StateUrl ?? "",
            PartySize = slot.PartySize,
            PartyMax = slot.PartyMax,
            Timestamps = slot.Timestamps,
            CustomTimestamp = slot.CustomTimestamp,
            CustomTimestampEndEnabled = slot.CustomTimestampEndEnabled,
            CustomTimestampEnd = slot.CustomTimestampEnd,
            LargeKey = slot.LargeImageKey ?? "",
            LargeText = slot.LargeImageText ?? "",
            LargeURL = slot.LargeImageUrl ?? "",
            SmallKey = slot.SmallImageKey ?? "",
            SmallText = slot.SmallImageText ?? "",
            SmallURL = slot.SmallImageUrl ?? "",
            Button1Text = slot.Button1Text ?? "",
            Button1URL = slot.Button1Url ?? "",
            Button2Text = slot.Button2Text ?? "",
            Button2URL = slot.Button2Url ?? "",
            Enabled = slot.Enabled,
            EnabledSpecified = true,
        };
    }

    /// <summary>
    /// Converts to an activity slot the same way the old app imported a .crp:
    /// Enabled defaults to true when the file has no Enabled element.
    /// </summary>
    public ActivitySlot ToActivitySlot(int pipe, string? label = null)
    {
        return new ActivitySlot
        {
            Label = label ?? (string.IsNullOrWhiteSpace(Name) ? "Imported preset" : Name),
            ApplicationId = ID ?? "",
            Pipe = pipe,
            Type = Type,
            Display = Display,
            Name = Name ?? "",
            Details = Details ?? "",
            DetailsUrl = DetailsURL ?? "",
            State = State ?? "",
            StateUrl = StateURL ?? "",
            PartySize = PartySize,
            PartyMax = PartyMax,
            Timestamps = Timestamps,
            CustomTimestamp = CustomTimestamp,
            CustomTimestampEndEnabled = CustomTimestampEndEnabled,
            CustomTimestampEnd = CustomTimestampEnd,
            LargeImageKey = LargeKey ?? "",
            LargeImageText = LargeText ?? "",
            LargeImageUrl = LargeURL ?? "",
            SmallImageKey = SmallKey ?? "",
            SmallImageText = SmallText ?? "",
            SmallImageUrl = SmallURL ?? "",
            Button1Text = Button1Text ?? "",
            Button1Url = Button1URL ?? "",
            Button2Text = Button2Text ?? "",
            Button2Url = Button2URL ?? "",
            Enabled = !EnabledSpecified || Enabled,
        };
    }
}
