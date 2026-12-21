using System.Globalization;
using MultiCustomRP.Core.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MultiCustomRP.Core.Models;

/// <summary>
/// Disk shape of one activity (used in slots.json, .cmrp and the old multi-RP-slots.json).
/// Property names and order match the old app. Unknown JSON properties are kept in
/// <see cref="ExtensionData"/> so loading and saving a newer file never drops data.
/// </summary>
[Serializable]
public sealed class StoredPresenceSlot
{
    public string SlotId { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public string Label { get; set; } = "";
    public string ApplicationId { get; set; } = "";
    public int Pipe { get; set; } = -1;
    public int Type { get; set; }
    public int Display { get; set; }
    public string Name { get; set; } = "";
    public string Details { get; set; } = "";
    public string DetailsUrl { get; set; } = "";
    public string State { get; set; } = "";
    public string StateUrl { get; set; } = "";
    public int PartySize { get; set; }
    public int PartyMax { get; set; }
    public int Timestamps { get; set; }

    [JsonConverter(typeof(LegacyJavaScriptDateConverter))]
    public DateTime CustomTimestamp { get; set; } = new(1969, 1, 1);

    public bool CustomTimestampEndEnabled { get; set; }

    [JsonConverter(typeof(LegacyJavaScriptDateConverter))]
    public DateTime CustomTimestampEnd { get; set; } = new(1969, 1, 1);

    public string LargeImageKey { get; set; } = "";
    public string LargeImageText { get; set; } = "";
    public string LargeImageUrl { get; set; } = "";
    public string SmallImageKey { get; set; } = "";
    public string SmallImageText { get; set; } = "";
    public string SmallImageUrl { get; set; } = "";
    public string Button1Text { get; set; } = "";
    public string Button1Url { get; set; } = "";
    public string Button2Text { get; set; } = "";
    public string Button2Url { get; set; } = "";

    [JsonExtensionData]
    public IDictionary<string, JToken>? ExtensionData { get; set; }

    public static StoredPresenceSlot FromActivitySlot(ActivitySlot? slot)
    {
        if (slot is null)
            return new StoredPresenceSlot();

        return new StoredPresenceSlot
        {
            SlotId = slot.SlotId ?? "",
            Enabled = slot.Enabled,
            Label = slot.Label ?? "",
            ApplicationId = slot.ApplicationId ?? "",
            Pipe = slot.Pipe,
            Type = slot.Type,
            Display = slot.Display,
            Name = slot.Name ?? "",
            Details = slot.Details ?? "",
            DetailsUrl = slot.DetailsUrl ?? "",
            State = slot.State ?? "",
            StateUrl = slot.StateUrl ?? "",
            PartySize = slot.PartySize,
            PartyMax = slot.PartyMax,
            Timestamps = slot.Timestamps,
            CustomTimestamp = slot.CustomTimestamp,
            CustomTimestampEndEnabled = slot.CustomTimestampEndEnabled,
            CustomTimestampEnd = slot.CustomTimestampEnd,
            LargeImageKey = slot.LargeImageKey ?? "",
            LargeImageText = slot.LargeImageText ?? "",
            LargeImageUrl = slot.LargeImageUrl ?? "",
            SmallImageKey = slot.SmallImageKey ?? "",
            SmallImageText = slot.SmallImageText ?? "",
            SmallImageUrl = slot.SmallImageUrl ?? "",
            Button1Text = slot.Button1Text ?? "",
            Button1Url = slot.Button1Url ?? "",
            Button2Text = slot.Button2Text ?? "",
            Button2Url = slot.Button2Url ?? "",
        };
    }

    public ActivitySlot ToActivitySlot()
    {
        return new ActivitySlot
        {
            SlotId = string.IsNullOrWhiteSpace(SlotId) ? Guid.NewGuid().ToString("N") : SlotId,
            Enabled = Enabled,
            Label = Label ?? "",
            ApplicationId = ApplicationId ?? "",
            Pipe = Pipe,
            Type = Type,
            Display = Display,
            Name = Name ?? "",
            Details = Details ?? "",
            DetailsUrl = DetailsUrl ?? "",
            State = State ?? "",
            StateUrl = StateUrl ?? "",
            PartySize = PartySize,
            PartyMax = PartyMax,
            Timestamps = Timestamps,
            CustomTimestamp = CustomTimestamp,
            CustomTimestampEndEnabled = CustomTimestampEndEnabled,
            CustomTimestampEnd = CustomTimestampEnd,
            LargeImageKey = LargeImageKey ?? "",
            LargeImageText = LargeImageText ?? "",
            LargeImageUrl = LargeImageUrl ?? "",
            SmallImageKey = SmallImageKey ?? "",
            SmallImageText = SmallImageText ?? "",
            SmallImageUrl = SmallImageUrl ?? "",
            Button1Text = Button1Text ?? "",
            Button1Url = Button1Url ?? "",
            Button2Text = Button2Text ?? "",
            Button2Url = Button2Url ?? "",
        };
    }

    public static StoredPresenceSlot FromLegacySettings(string? id, string? type, string? display, string? name,
        string? details, string? detailsUrl, string? state, string? stateUrl, string? partySize, string? partyMax,
        string? timestamps, string? customTimestamp, string? customTimestampEndEnabled, string? customTimestampEnd,
        string? largeKey, string? largeText, string? largeUrl, string? smallKey, string? smallText, string? smallUrl,
        string? button1Text, string? button1Url, string? button2Text, string? button2Url, string? pipe)
    {
        return new StoredPresenceSlot
        {
            ApplicationId = id ?? "",
            Type = ParseInt(type),
            Display = ParseInt(display),
            Name = name ?? "",
            Details = details ?? "",
            DetailsUrl = detailsUrl ?? "",
            State = state ?? "",
            StateUrl = stateUrl ?? "",
            PartySize = ParseInt(partySize),
            PartyMax = ParseInt(partyMax),
            Timestamps = ParseInt(timestamps),
            CustomTimestamp = ParseDateOr(customTimestamp, new DateTime(1969, 1, 1)),
            CustomTimestampEndEnabled = ParseBool(customTimestampEndEnabled),
            CustomTimestampEnd = ParseDateOr(customTimestampEnd, new DateTime(1969, 1, 1)),
            LargeImageKey = largeKey ?? "",
            LargeImageText = largeText ?? "",
            LargeImageUrl = largeUrl ?? "",
            SmallImageKey = smallKey ?? "",
            SmallImageText = smallText ?? "",
            SmallImageUrl = smallUrl ?? "",
            Button1Text = button1Text ?? "",
            Button1Url = button1Url ?? "",
            Button2Text = button2Text ?? "",
            Button2Url = button2Url ?? "",
            Pipe = ParseInt(pipe, -1),
        };
    }

    private static int ParseInt(string? value, int fallback = 0) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : fallback;

    private static bool ParseBool(string? value) =>
        bool.TryParse(value, out bool parsed) && parsed;

    private static DateTime ParseDateOr(string? value, DateTime fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
            return fallback;

        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var inv))
            return DateTime.SpecifyKind(inv, DateTimeKind.Unspecified);

        if (DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out var cur))
            return DateTime.SpecifyKind(cur, DateTimeKind.Unspecified);

        return fallback;
    }
}
