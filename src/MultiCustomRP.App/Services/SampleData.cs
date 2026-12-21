using DiscordRPC;
using MultiCustomRP.Core.Models;

namespace MultiCustomRP.App.Services;

/// <summary>Sample activities shown while Discord wiring is deferred.</summary>
public static class SampleData
{
    public static IReadOnlyList<ActivitySlot> CreateSlots(DateTime startedUtc)
    {
        DateTime localNow = DateTime.Now;
        DateTime customStart = DateTime.SpecifyKind(
            new DateTime(localNow.Year, localNow.Month, localNow.Day, localNow.Hour, localNow.Minute, 0).AddMinutes(-10),
            DateTimeKind.Unspecified);
        DateTime customEnd = DateTime.SpecifyKind(customStart.AddMinutes(30), DateTimeKind.Unspecified);

        var playing = new ActivitySlot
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
            Button1Url = "https://freebuff.com",
            Button2Text = "GitHub",
            Button2Url = "https://github.com/",
        };

        var listening = new ActivitySlot
        {
            Label = "Spotify",
            Enabled = true,
            ApplicationId = "677226551607033903",
            Type = (int)ActivityType.Listening,
            Display = (int)StatusDisplayType.Name,
            Name = "Spotify",
            Details = "The Weeknd",
            State = "Try Me",
            Timestamps = (int)ActivityTimestampType.SinceLastConnection,
            LargeImageKey = "spotify",
            LargeImageText = "Spotify",
            SmallImageKey = "play",
            SmallImageText = "Spotify",
            Button1Text = "استمع الآن",
            Button1Url = "https://open.spotify.com/",
        };

        var watching = new ActivitySlot
        {
            Label = "YouTube",
            Enabled = true,
            ApplicationId = "834116350884577280",
            Type = (int)ActivityType.Watching,
            Display = (int)StatusDisplayType.Name,
            Name = "YouTube",
            Details = "Building a WPF app in .NET 11",
            State = "dotnet",
            Timestamps = (int)ActivityTimestampType.SinceStartup,
            LargeImageKey = "youtube",
            LargeImageText = "YouTube",
            SmallImageKey = "live",
            SmallImageText = "LIVE",
        };

        var competing = new ActivitySlot
        {
            Label = "Valorant",
            Enabled = false,
            ApplicationId = "123456789012345678",
            Type = (int)ActivityType.Competing,
            Display = (int)StatusDisplayType.Name,
            Name = "Valorant",
            Details = "Competitive Match",
            State = "Ascent — 7 : 5",
            PartySize = 3,
            PartyMax = 5,
            Timestamps = (int)ActivityTimestampType.Custom,
            CustomTimestamp = customStart,
            CustomTimestampEndEnabled = true,
            CustomTimestampEnd = customEnd,
            LargeImageKey = "valorant",
            LargeImageText = "Valorant",
            Button1Text = "العب معي",
            Button1Url = "https://playvalorant.com/",
        };

        _ = startedUtc;
        return [playing, listening, watching, competing];
    }
}
