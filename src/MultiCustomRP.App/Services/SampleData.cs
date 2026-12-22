using DiscordRPC;
using MultiCustomRP.Core.Models;

namespace MultiCustomRP.App.Services;

/// <summary>Start data: one fresh activity with the user's application ID.</summary>
public static class SampleData
{
    public static IReadOnlyList<ActivitySlot> CreateSlots(DateTime startedUtc)
    {
        _ = startedUtc;

        var activity = new ActivitySlot
        {
            Label = "Freebuff",
            Enabled = true,
            ApplicationId = "1440799915340206191",
            Type = (int)ActivityType.Playing,
            Display = (int)StatusDisplayType.State,
            Name = "Freebuff",
            Details = "Coding with Freebuff",
            State = "Building Multi-CustomRP in .NET 11",
            PartySize = 2,
            PartyMax = 5,
            Timestamps = (int)ActivityTimestampType.SinceLastConnection,
            LargeImageKey = "freebuff",
            LargeImageText = "Freebuff",
            SmallImageKey = "code",
            SmallImageText = ".NET 11",
            Button1Text = "Freebuff",
            Button1Url = "https://freebuff.com/",
            Button2Text = "GitHub",
            Button2Url = "https://github.com/",
        };

        return [activity];
    }
}
