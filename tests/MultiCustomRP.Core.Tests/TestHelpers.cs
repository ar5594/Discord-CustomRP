using DiscordRPC;
using MultiCustomRP.Core.Models;

namespace MultiCustomRP.Core.Tests;

internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "MultiCustomRP.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] parts) =>
        System.IO.Path.Combine([Path, .. parts]);

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
        catch
        {
        }
    }
}

internal static class TestData
{
    public static ActivitySlot FullSlot(string slotId = "slot-one")
    {
        return new ActivitySlot
        {
            SlotId = slotId,
            Enabled = false,
            Label = "أنشطتي — Music",
            ApplicationId = "896771305108553788",
            Pipe = 2,
            Type = (int)ActivityType.Listening,
            Display = (int)StatusDisplayType.State,
            Name = "Name value",
            Details = "Details value — تفاصيل",
            DetailsUrl = "https://example.com/details",
            State = "State value",
            StateUrl = "https://example.com/state",
            PartySize = 2,
            PartyMax = 5,
            Timestamps = (int)ActivityTimestampType.Custom,
            CustomTimestamp = new DateTime(2026, 5, 1, 12, 34, 56),
            CustomTimestampEndEnabled = true,
            CustomTimestampEnd = new DateTime(2026, 5, 2, 1, 2, 3),
            LargeImageKey = "large_key",
            LargeImageText = "Large text",
            LargeImageUrl = "https://example.com/large.png",
            SmallImageKey = "small_key",
            SmallImageText = "Small text",
            SmallImageUrl = "https://example.com/small.png",
            Button1Text = "Button one",
            Button1Url = "https://example.com/one",
            Button2Text = "Button two",
            Button2Url = "https://example.com/two",
        };
    }
}
