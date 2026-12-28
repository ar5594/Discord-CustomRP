using DiscordRPC;
using MultiCustomRP.Core.Discord;
using MultiCustomRP.Core.Models;
using Xunit;

namespace MultiCustomRP.Core.Tests;

public sealed class PresenceBuilderTests
{
    private static readonly DateTime UtcNow = new(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime LocalNow = new(2026, 6, 1, 13, 0, 0, DateTimeKind.Unspecified);

    private static PresenceBuildContext Context(DateTime? connected = null, DateTime? started = null) => new()
    {
        TimestampConnectedUtc = connected ?? new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc),
        TimestampStartedUtc = started ?? new DateTime(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc),
        UtcNow = UtcNow,
        LocalNow = LocalNow,
    };

    private static ActivitySlot BasicSlot() => new()
    {
        SlotId = "s",
        ApplicationId = "896771305108553788",
        Name = "My Name",
        Details = "Hello",
        State = "World",
        Type = (int)ActivityType.Playing,
        Display = (int)StatusDisplayType.Name,
        Timestamps = (int)ActivityTimestampType.SinceLastConnection,
    };

    [Fact]
    public void Build_BasicPlaying_UsesFieldsPartyButtonsAndConnectedTime()
    {
        var slot = BasicSlot();
        slot.PartySize = 2;
        slot.PartyMax = 5;
        slot.Button1Text = "Button one";
        slot.Button1Url = "example.com/one";
        slot.Button2Text = "Button two";
        slot.Button2Url = "https://example.com/two";

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        Assert.Equal("", result.ErrorMessage);
        var rp = result.Presence!;
        Assert.Equal(ActivityType.Playing, rp.Type);
        Assert.Equal(StatusDisplayType.Name, rp.StatusDisplay);
        Assert.Equal("Hello", rp.Details);
        Assert.Equal("World", rp.State);
        Assert.Equal("CustomRP", rp.Party.ID);
        Assert.Equal(2, rp.Party.Size);
        Assert.Equal(5, rp.Party.Max);
        Assert.Equal(new DateTime(2026, 6, 1, 9, 0, 0, DateTimeKind.Utc), rp.Timestamps.Start);
        Assert.Null(rp.Timestamps.End);
        Assert.Equal(2, rp.Buttons.Length);
        Assert.Equal("Button one", rp.Buttons[0].Label);
        Assert.Equal("https://example.com/one", rp.Buttons[0].Url);
        Assert.Equal("Button two", rp.Buttons[1].Label);
        Assert.Equal("https://example.com/two", rp.Buttons[1].Url);
        Assert.False(result.NeedsLocalTimeTimer);
        Assert.Equal("https://example.com/one", slot.Button1Url);
    }

    [Fact]
    public void Build_PartyOnlyWhenSizeAndMaxPositive()
    {
        var slot = BasicSlot();
        slot.PartySize = 0;
        slot.PartyMax = 0;
        var result = PresenceBuilder.Build(slot, Context());
        Assert.True(result.Success);
        Assert.True(string.IsNullOrEmpty(result.Presence!.Party.ID));

        slot = BasicSlot();
        slot.PartySize = 3;
        slot.PartyMax = 0;
        result = PresenceBuilder.Build(slot, Context());
        Assert.True(result.Success);
        Assert.Equal(3, slot.PartyMax); // builder raises Max like the old app
        Assert.Equal("CustomRP", result.Presence!.Party.ID);
        Assert.Equal(3, result.Presence.Party.Max);
    }

    [Fact]
    public void Build_NonPlayingTypesKeepTheirType()
    {
        foreach (var type in new[] { ActivityType.Listening, ActivityType.Watching, ActivityType.Competing })
        {
            var slot = BasicSlot();
            slot.Type = (int)type;
            var result = PresenceBuilder.Build(slot, Context());
            Assert.True(result.Success);
            Assert.Equal(type, result.Presence!.Type);
        }
    }

    [Fact]
    public void Build_DisplayTypeIsPassedThrough()
    {
        var slot = BasicSlot();
        slot.Display = (int)StatusDisplayType.State;

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        Assert.Equal(StatusDisplayType.State, result.Presence!.StatusDisplay);
    }

    [Fact]
    public void Build_LeadingNonBreakingSpace_IsNormalisedWithZeroWidthSpace()
    {
        var slot = BasicSlot();
        slot.Details = "\u00A0Hello";
        slot.State = "\u00A0\u00A0World";

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        // Same quirk as the old builder: short strings starting with NBSP just get a leading ZWSP.
        Assert.Equal("\u200B\u00A0Hello", result.Presence!.Details);
        Assert.Equal("\u200B\u00A0\u00A0World", result.Presence.State);
    }

    [Fact]
    public void Build_ProxiesDiscordCdnImageLinksAndKeepsOtherKeys()
    {
        var slot = BasicSlot();
        slot.LargeImageKey = "https://cdn.discordapp.com/attachments/1/2/pic.png";
        slot.SmallImageKey = "my_small_asset";
        slot.LargeImageText = "Big";
        slot.SmallImageText = "Small";

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        Assert.Equal("https://customrp.xyz/proxy/attachments/1/2/pic.png", result.Presence!.Assets.LargeImageKey);
        Assert.Equal("my_small_asset", result.Presence.Assets.SmallImageKey);
        // The proxy rewrite is sent to Discord only; the saved slot keeps the original CDN link.
        Assert.Equal("https://cdn.discordapp.com/attachments/1/2/pic.png", slot.LargeImageKey);
        Assert.Equal("Big", result.Presence.Assets.LargeImageText);
        Assert.Equal("Small", result.Presence.Assets.SmallImageText);
    }

    [Fact]
    public void Build_Proxify_RewritesDiscordCdnAndCatboxHosts()
    {
        Assert.Equal("https://customrp.xyz/proxy/a/b.png", PresenceBuilder.Proxify("https://cdn.discordapp.com/a/b.png"));
        Assert.Equal("https://customrp.xyz/proxy/a/b.png", PresenceBuilder.Proxify("https://media.discordapp.net/a/b.png"));
        Assert.Equal(
            "https://images.weserv.nl/u4y0iw.gif?url=https%3A%2F%2Ffiles.catbox.moe%2Fu4y0iw.gif&n=-1&w=512&h=512&fit=contain&bg=transparent",
            PresenceBuilder.Proxify("https://files.catbox.moe/u4y0iw.gif"));
        Assert.Equal(
            "https://images.weserv.nl/a.png?url=https%3A%2F%2Flitterbox.catbox.moe%2Fresources%2Fa.png&n=-1&w=512&h=512&fit=contain&bg=transparent",
            PresenceBuilder.Proxify("https://litterbox.catbox.moe/resources/a.png"));
        Assert.Equal("https://example.com/a/b.png", PresenceBuilder.Proxify("https://example.com/a/b.png"));
        Assert.Equal("asset_key", PresenceBuilder.Proxify("asset_key"));
        Assert.Equal("", PresenceBuilder.Proxify(""));
        Assert.Equal("", PresenceBuilder.Proxify(null));
    }

    [Fact]
    public void Build_CatboxGif_IsSentThroughImageProxyAndKeepsSavedLink()
    {
        var slot = BasicSlot();
        slot.LargeImageKey = "https://files.catbox.moe/u4y0iw.gif";

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        Assert.Equal(
            "https://images.weserv.nl/u4y0iw.gif?url=https%3A%2F%2Ffiles.catbox.moe%2Fu4y0iw.gif&n=-1&w=512&h=512&fit=contain&bg=transparent",
            result.Presence!.Assets.LargeImageKey);
        Assert.Equal("https://files.catbox.moe/u4y0iw.gif", slot.LargeImageKey);
    }

    [Fact]
    public void Build_ImageUrlTooLongForDiscord_ReturnsImageErrorField()
    {
        var longKey = "https://media.discordapp.net/" + new string('a', 400);
        foreach (bool large in new[] { true, false })
        {
            var slot = BasicSlot();
            if (large)
                slot.LargeImageKey = longKey;
            else
                slot.SmallImageKey = longKey;

            var result = PresenceBuilder.Build(slot, Context());

            Assert.False(result.Success);
            Assert.Null(result.Presence);
            Assert.Equal(large ? "Large" : "Small", result.ImageErrorField);
            Assert.Equal("", result.ErrorMessage);
        }
    }

    [Fact]
    public void Build_TruncatesUrlsToFieldLimitsAndAddsScheme()
    {
        var slot = BasicSlot();
        string longDetailsUrl = "example.com/" + new string('d', 400);
        string longButtonUrl = "https://example.com/" + new string('b', 700);
        slot.DetailsUrl = "  " + longDetailsUrl + "  ";
        slot.StateUrl = "sub.example.com/state";
        slot.Button1Text = "Open";
        slot.Button1Url = longButtonUrl;

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        Assert.Equal(256, result.Presence!.DetailsUrl!.Length);
        Assert.StartsWith("https://example.com/dddd", result.Presence.DetailsUrl);
        Assert.Equal("https://sub.example.com/state", result.Presence.StateUrl);
        Assert.Equal(512, result.Presence.Buttons[0].Url.Length);
        Assert.Equal(512, slot.Button1Url.Length);
        Assert.Equal(256, slot.DetailsUrl.Length);
    }

    [Fact]
    public void Build_ButtonOnlyAddedWhenTextAndUrlAreBothPresent()
    {
        var slot = BasicSlot();
        slot.Button1Text = "Only text";
        slot.Button1Url = "";
        slot.Button2Text = "";
        slot.Button2Url = "https://example.com/two";

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        Assert.Empty(result.Presence!.Buttons ?? []);
    }

    [Fact]
    public void Build_ButtonTextTooLong_ReturnsInvalidUrlError()
    {
        var slot = BasicSlot();
        slot.Button1Text = new string('x', 40);
        slot.Button1Url = "https://example.com/one";

        var result = PresenceBuilder.Build(slot, Context());

        Assert.False(result.Success);
        Assert.Null(result.Presence);
        Assert.Equal(PresenceBuildErrors.InvalidUrl, result.ErrorMessage);
    }

    [Fact]
    public void Build_InvalidButtonUrl_ReturnsInvalidUrlError()
    {
        var slot = BasicSlot();
        slot.Button1Text = "Valid";
        slot.Button1Url = "ht!tp:bad url with spaces";

        var result = PresenceBuilder.Build(slot, Context());

        Assert.False(result.Success);
        Assert.Equal(PresenceBuildErrors.InvalidUrl, result.ErrorMessage);
    }

    [Fact]
    public void Build_ImageTextTooLong_ReturnsLibraryErrorMessage()
    {
        var slot = BasicSlot();
        slot.LargeImageKey = "asset";
        slot.LargeImageText = new string('t', 200);

        var result = PresenceBuilder.Build(slot, Context());

        Assert.False(result.Success);
        Assert.Null(result.Presence);
        Assert.NotEqual("", result.ErrorMessage);
        Assert.Equal("", result.ImageErrorField);
    }

    [Fact]
    public void Timestamps_SinceStartup_UsesStartedTime()
    {
        var slot = BasicSlot();
        slot.Timestamps = (int)ActivityTimestampType.SinceStartup;

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        Assert.Equal(new DateTime(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc), result.Presence!.Timestamps.Start);
    }

    [Fact]
    public void Timestamps_SincePresenceUpdate_UsesCurrentTime()
    {
        var slot = BasicSlot();
        slot.Timestamps = (int)ActivityTimestampType.SincePresenceUpdate;

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        Assert.Equal(UtcNow, result.Presence!.Timestamps.Start);
    }

    [Fact]
    public void Timestamps_LocalTime_StartsAtLocalMidnightAndNeedsTimer()
    {
        var slot = BasicSlot();
        slot.Timestamps = (int)ActivityTimestampType.LocalTime;

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        Assert.True(result.NeedsLocalTimeTimer);
        // Local time is 13:00, so UTC start = 10:00 UTC - 13h = 21:00 UTC the day before.
        Assert.Equal(new DateTime(2026, 5, 31, 21, 0, 0, DateTimeKind.Utc), result.Presence!.Timestamps.Start);
        Assert.Null(result.Presence.Timestamps.End);
    }

    [Fact]
    public void Timestamps_CustomPast_NoEnd_IsSince()
    {
        var slot = BasicSlot();
        slot.Timestamps = (int)ActivityTimestampType.Custom;
        slot.CustomTimestamp = new DateTime(2026, 1, 1, 12, 0, 0);
        slot.CustomTimestampEndEnabled = false;

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        Assert.Equal(slot.CustomTimestamp.ToUniversalTime(), result.Presence!.Timestamps.Start);
        Assert.Null(result.Presence.Timestamps.End);
    }

    [Fact]
    public void Timestamps_CustomFuture_NoEnd_CountsDownToStart()
    {
        var slot = BasicSlot();
        slot.Timestamps = (int)ActivityTimestampType.Custom;
        slot.CustomTimestamp = new DateTime(2027, 1, 1, 12, 0, 0);
        slot.CustomTimestampEndEnabled = false;

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        Assert.Equal(UtcNow, result.Presence!.Timestamps.Start);
        Assert.Equal(slot.CustomTimestamp.ToUniversalTime(), result.Presence.Timestamps.End);
    }

    [Fact]
    public void Timestamps_CustomWithEnd_UsesStartAndEnd()
    {
        var slot = BasicSlot();
        slot.Timestamps = (int)ActivityTimestampType.Custom;
        slot.CustomTimestamp = new DateTime(2026, 6, 1, 12, 0, 0);
        slot.CustomTimestampEndEnabled = true;
        slot.CustomTimestampEnd = new DateTime(2026, 6, 1, 14, 0, 0);

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        Assert.Equal(slot.CustomTimestamp.ToUniversalTime(), result.Presence!.Timestamps.Start);
        Assert.Equal(slot.CustomTimestampEnd.ToUniversalTime(), result.Presence.Timestamps.End);
    }

    [Fact]
    public void Build_DoesNotModifyNonNormalisedFields()
    {
        var slot = BasicSlot();
        slot.Name = "Keep me";
        slot.Details = "Keep details";
        slot.State = "Keep state";

        var result = PresenceBuilder.Build(slot, Context());

        Assert.True(result.Success);
        Assert.Equal("Keep me", slot.Name);
        Assert.Equal("Keep details", slot.Details);
        Assert.Equal("Keep state", slot.State);
    }
}
