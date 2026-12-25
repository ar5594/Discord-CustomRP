using DiscordRPC;

namespace MultiCustomRP.Core.Models;

/// <summary>
/// One Rich Presence activity with its own Discord application ID.
/// Field names and defaults match the old Multi-CustomRP slot so presets and
/// storage files keep the same shape.
/// </summary>
[Serializable]
public sealed class ActivitySlot
{
    public const int DefaultApplicationIdMaxLength = Validation.FieldLimits.ApplicationId;
    public const int NoType = -1;

    public string SlotId { get; set; } = Guid.NewGuid().ToString("N");
    public bool Enabled { get; set; } = true;
    public string Label { get; set; } = "Activity 1";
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
    public DateTime CustomTimestamp { get; set; } = new(1969, 1, 1);
    public bool CustomTimestampEndEnabled { get; set; }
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

    public ActivityType ActivityType => (ActivityType)Type;
    public StatusDisplayType StatusDisplay => (StatusDisplayType)Display;
    public ActivityTimestampType TimestampType => (ActivityTimestampType)Timestamps;

    public static ActivitySlot CreateDefault(string label, string applicationId = "", int pipe = -1) =>
        new()
        {
            Label = label,
            ApplicationId = applicationId,
            Pipe = pipe,
        };

    /// <summary>Resets every presence field, keeps a clean slot. Mirrors the old "New preset" defaults.</summary>
    public void ClearToNewPresetDefaults(int activityIndex)
    {
        ApplicationId = "";
        Name = "";
        Label = $"Activity {activityIndex}";
        Type = NoType;
        Display = (int)StatusDisplayType.Name;
        Details = "";
        DetailsUrl = "";
        State = "";
        StateUrl = "";
        PartySize = 0;
        PartyMax = 0;
        Timestamps = (int)ActivityTimestampType.SinceLastConnection;
        CustomTimestamp = new DateTime(1969, 1, 1);
        CustomTimestampEndEnabled = false;
        CustomTimestampEnd = new DateTime(1969, 1, 1);
        LargeImageKey = "";
        LargeImageText = "";
        LargeImageUrl = "";
        SmallImageKey = "";
        SmallImageText = "";
        SmallImageUrl = "";
        Button1Text = "";
        Button1Url = "";
        Button2Text = "";
        Button2Url = "";
        Enabled = true;
    }

    /// <summary>Copies every persistent field into a new object with the same slot ID.</summary>
    public ActivitySlot Copy() => new()
    {
        SlotId = SlotId,
        Enabled = Enabled,
        Label = Label,
        ApplicationId = ApplicationId,
        Pipe = Pipe,
        Type = Type,
        Display = Display,
        Name = Name,
        Details = Details,
        DetailsUrl = DetailsUrl,
        State = State,
        StateUrl = StateUrl,
        PartySize = PartySize,
        PartyMax = PartyMax,
        Timestamps = Timestamps,
        CustomTimestamp = CustomTimestamp,
        CustomTimestampEndEnabled = CustomTimestampEndEnabled,
        CustomTimestampEnd = CustomTimestampEnd,
        LargeImageKey = LargeImageKey,
        LargeImageText = LargeImageText,
        LargeImageUrl = LargeImageUrl,
        SmallImageKey = SmallImageKey,
        SmallImageText = SmallImageText,
        SmallImageUrl = SmallImageUrl,
        Button1Text = Button1Text,
        Button1Url = Button1Url,
        Button2Text = Button2Text,
        Button2Url = Button2Url,
    };

    /// <summary>
    /// Duplicate action: new slot ID, label "&lt;old&gt; copy", empty application ID
    /// (two enabled activities may not share one ID).
    /// </summary>
    public ActivitySlot Duplicate(string? newLabel = null)
    {
        var copy = Copy();
        copy.SlotId = Guid.NewGuid().ToString("N");
        copy.Label = newLabel ?? (Label + " copy");
        copy.ApplicationId = "";
        return copy;
    }

    /// <summary>Copies presence fields from another slot, keeping this slot's ID.</summary>
    public void ApplyPresenceFieldsFrom(ActivitySlot source)
    {
        ArgumentNullException.ThrowIfNull(source);

        Enabled = source.Enabled;
        Label = source.Label;
        ApplicationId = source.ApplicationId ?? "";
        Pipe = source.Pipe;
        Type = source.Type;
        Display = source.Display;
        Name = source.Name ?? "";
        Details = source.Details ?? "";
        DetailsUrl = source.DetailsUrl ?? "";
        State = source.State ?? "";
        StateUrl = source.StateUrl ?? "";
        PartySize = source.PartySize;
        PartyMax = source.PartyMax;
        Timestamps = source.Timestamps;
        CustomTimestamp = source.CustomTimestamp;
        CustomTimestampEndEnabled = source.CustomTimestampEndEnabled;
        CustomTimestampEnd = source.CustomTimestampEnd;
        LargeImageKey = source.LargeImageKey ?? "";
        LargeImageText = source.LargeImageText ?? "";
        LargeImageUrl = source.LargeImageUrl ?? "";
        SmallImageKey = source.SmallImageKey ?? "";
        SmallImageText = source.SmallImageText ?? "";
        SmallImageUrl = source.SmallImageUrl ?? "";
        Button1Text = source.Button1Text ?? "";
        Button1Url = source.Button1Url ?? "";
        Button2Text = source.Button2Text ?? "";
        Button2Url = source.Button2Url ?? "";
    }
}
