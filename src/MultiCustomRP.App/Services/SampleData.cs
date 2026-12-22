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
            Label = "MoonRider",
            Enabled = true,
            ApplicationId = "1440799915340206191",
            // Watching shows next to another app's Playing card (e.g. the Freebuff app),
            // while Discord keeps only one Playing card per user.
            Type = (int)ActivityType.Watching,
            Display = (int)StatusDisplayType.State,
            Name = "MoonRider",
            Details = "Random test 4729",
            State = "Checking presence 8391",
            PartySize = 2,
            PartyMax = 5,
            Timestamps = (int)ActivityTimestampType.SinceLastConnection,
            LargeImageKey = "freebuff",
            LargeImageText = "MoonRider",
            SmallImageKey = "code",
            SmallImageText = "Small 42",
            Button1Text = "Moon Site",
            Button1Url = "https://example.com/",
            Button2Text = "Second Link",
            Button2Url = "https://example.org/",
        };

        return [activity];
    }
}
