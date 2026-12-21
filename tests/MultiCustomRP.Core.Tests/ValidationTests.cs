using DiscordRPC;
using MultiCustomRP.Core.Models;
using MultiCustomRP.Core.Validation;
using Xunit;

namespace MultiCustomRP.Core.Tests;

public sealed class ValidationTests
{
    private static ActivitySlot Slot(string id, bool enabled, ActivityType type = ActivityType.Watching, string appId = "")
    {
        return new ActivitySlot
        {
            SlotId = id,
            Enabled = enabled,
            Type = (int)type,
            ApplicationId = appId,
        };
    }

    [Fact]
    public void FullSlot_HasNoIssues()
    {
        Assert.Empty(SlotValidator.Validate(TestData.FullSlot(), connectRequirements: true));
        Assert.True(SlotValidator.IsValid(TestData.FullSlot(), connectRequirements: true));
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("Details")]
    [InlineData("State")]
    [InlineData("DetailsUrl")]
    [InlineData("StateUrl")]
    [InlineData("LargeImageText")]
    [InlineData("SmallImageText")]
    [InlineData("LargeImageUrl")]
    [InlineData("SmallImageUrl")]
    public void SingleCharacterText_IsError(string field)
    {
        var slot = TestData.FullSlot();
        typeof(ActivitySlot).GetProperty(field)!.SetValue(slot, "a");

        var issue = Assert.Single(SlotValidator.Validate(slot), i => i.Field == field);
        Assert.Equal(ValidationCodes.SingleCharacter, issue.Code);
        Assert.True(issue.IsError);
    }

    [Fact]
    public void SingleCharacterButtonText_IsError()
    {
        var slot = TestData.FullSlot();
        slot.Button1Text = "a";

        var issue = Assert.Single(SlotValidator.Validate(slot), i => i.Field == nameof(ActivitySlot.Button1Text));
        Assert.Equal(ValidationCodes.SingleCharacter, issue.Code);
    }

    [Fact]
    public void LengthLimits_MatchOldEditorAndDiscord()
    {
        var slot = TestData.FullSlot();
        slot.Name = new string('a', 256);
        slot.Details = new string('b', 128);
        slot.State = new string('c', 128);
        slot.LargeImageText = new string('d', 128);
        slot.SmallImageText = new string('e', 128);
        slot.DetailsUrl = "https://example.com/" + new string('f', 256 - 20);
        slot.StateUrl = "https://example.com/" + new string('g', 256 - 20);
        slot.LargeImageUrl = "https://example.com/" + new string('h', 256 - 20);
        slot.SmallImageUrl = "https://example.com/" + new string('i', 256 - 20);
        slot.Button1Url = "https://example.com/" + new string('j', 512 - 20);
        slot.Button2Url = "https://example.com/" + new string('k', 512 - 20);
        slot.ApplicationId = new string('1', 19);
        Assert.Empty(SlotValidator.Validate(slot));

        slot.Name = new string('a', 257);
        slot.Details = new string('b', 129);
        slot.State = new string('c', 129);
        slot.LargeImageText = new string('d', 129);
        slot.SmallImageText = new string('e', 129);
        slot.DetailsUrl = "https://example.com/" + new string('f', 257 - 20);
        slot.StateUrl = "https://example.com/" + new string('g', 257 - 20);
        slot.LargeImageUrl = "https://example.com/" + new string('h', 257 - 20);
        slot.SmallImageUrl = "https://example.com/" + new string('i', 257 - 20);
        slot.Button1Url = "https://example.com/" + new string('j', 513 - 20);
        slot.Button2Url = "https://example.com/" + new string('k', 513 - 20);
        slot.ApplicationId = new string('1', 20);

        var issues = SlotValidator.Validate(slot);
        foreach (string field in new[]
                 {
                     "Name", "Details", "State", "LargeImageText", "SmallImageText",
                     "DetailsUrl", "StateUrl", "LargeImageUrl", "SmallImageUrl", "Button1Url", "Button2Url", "ApplicationId",
                 })
        {
            Assert.Contains(issues, i => i.Field == field && i.Code == ValidationCodes.TooLong);
        }
    }

    [Fact]
    public void ButtonText_LimitIs31Utf8Bytes()
    {
        var slot = TestData.FullSlot();
        slot.Button1Text = new string('a', 31);
        Assert.DoesNotContain(SlotValidator.Validate(slot), i => i.Field == nameof(ActivitySlot.Button1Text));

        slot.Button1Text = new string('a', 32);
        Assert.Contains(SlotValidator.Validate(slot),
            i => i.Field == nameof(ActivitySlot.Button1Text) && i.Code == ValidationCodes.TooLongBytes);

        slot.Button1Text = new string('م', 15); // 30 bytes
        Assert.DoesNotContain(SlotValidator.Validate(slot), i => i.Field == nameof(ActivitySlot.Button1Text));

        slot.Button1Text = new string('م', 16); // 32 bytes
        Assert.Contains(SlotValidator.Validate(slot),
            i => i.Field == nameof(ActivitySlot.Button1Text) && i.Code == ValidationCodes.TooLongBytes);
    }

    [Fact]
    public void ButtonWithoutPair_IsWarningOnly()
    {
        var slot = TestData.FullSlot();
        slot.Button1Url = "";
        slot.Button2Text = "";

        var issues = SlotValidator.Validate(slot);

        Assert.Contains(issues, i => i.Field == nameof(ActivitySlot.Button1Url) &&
                                     i.Code == ValidationCodes.ButtonMissingUrl && i.Severity == ValidationSeverity.Warning);
        Assert.Contains(issues, i => i.Field == nameof(ActivitySlot.Button2Text) &&
                                     i.Code == ValidationCodes.ButtonMissingText && i.Severity == ValidationSeverity.Warning);
        Assert.True(SlotValidator.IsValid(slot));
    }

    [Fact]
    public void ApplicationId_RequiredOnlyForConnect()
    {
        var slot = TestData.FullSlot();
        slot.ApplicationId = "  ";

        Assert.DoesNotContain(SlotValidator.Validate(slot), i => i.Code == ValidationCodes.Required);
        Assert.Contains(SlotValidator.Validate(slot, connectRequirements: true),
            i => i.Field == nameof(ActivitySlot.ApplicationId) && i.Code == ValidationCodes.Required);
    }

    [Fact]
    public void NegativePartyNumbers_AreErrors()
    {
        var slot = TestData.FullSlot();
        slot.PartySize = -1;
        slot.PartyMax = -2;

        var issues = SlotValidator.Validate(slot);
        Assert.Contains(issues, i => i.Field == nameof(ActivitySlot.PartySize) && i.Code == ValidationCodes.NegativeNumber);
        Assert.Contains(issues, i => i.Field == nameof(ActivitySlot.PartyMax) && i.Code == ValidationCodes.NegativeNumber);
    }

    [Fact]
    public void ApplyLegacyFixes_TrimsAndFixesParty()
    {
        var slot = TestData.FullSlot();
        slot.ApplicationId = " 123 ";
        slot.DetailsUrl = "  https://example.com/d  ";
        slot.LargeImageKey = " key ";
        slot.LargeImageUrl = " https://example.com/l.png ";
        slot.StateUrl = " https://example.com/s ";
        slot.SmallImageKey = " sk ";
        slot.SmallImageUrl = " https://example.com/sm.png ";
        slot.Button1Url = " https://example.com/b1 ";
        slot.Button2Url = " https://example.com/b2 ";
        slot.PartySize = 7;
        slot.PartyMax = 3;

        SlotValidator.ApplyLegacyFixes(slot);

        Assert.Equal("123", slot.ApplicationId);
        Assert.Equal("https://example.com/d", slot.DetailsUrl);
        Assert.Equal("https://example.com/s", slot.StateUrl);
        Assert.Equal("key", slot.LargeImageKey);
        Assert.Equal("https://example.com/l.png", slot.LargeImageUrl);
        Assert.Equal("sk", slot.SmallImageKey);
        Assert.Equal("https://example.com/sm.png", slot.SmallImageUrl);
        Assert.Equal("https://example.com/b1", slot.Button1Url);
        Assert.Equal("https://example.com/b2", slot.Button2Url);
        Assert.Equal(7, slot.PartyMax);
    }

    // ---------- Chart rules ----------

    [Fact]
    public void SixEnabledSlots_InMulti_IsError()
    {
        var slots = Enumerable.Range(1, 6)
            .Select(i => Slot("s" + i, true, ActivityType.Watching, "100" + i))
            .ToList();

        Assert.Contains(ActivityChartValidator.ValidateChart(slots, RpcMode.Multi),
            i => i.Code == ValidationCodes.MaxEnabled);
        Assert.DoesNotContain(ActivityChartValidator.ValidateChart(slots, RpcMode.Legacy),
            i => i.Code == ValidationCodes.MaxEnabled);
    }

    [Fact]
    public void DuplicateEnabledApplicationId_IsErrorOnlyInMulti()
    {
        var slots = new List<ActivitySlot>
        {
            Slot("a", true, ActivityType.Watching, "123"),
            Slot("b", true, ActivityType.Listening, " 123 "),
            Slot("c", false, ActivityType.Competing, "123"),
        };

        Assert.Contains(ActivityChartValidator.ValidateChart(slots, RpcMode.Multi),
            i => i.Code == ValidationCodes.DuplicateApplicationId);
        Assert.DoesNotContain(ActivityChartValidator.ValidateChart(slots, RpcMode.Legacy),
            i => i.Code == ValidationCodes.DuplicateApplicationId);

        slots[1].Enabled = false;
        Assert.DoesNotContain(ActivityChartValidator.ValidateChart(slots, RpcMode.Multi),
            i => i.Code == ValidationCodes.DuplicateApplicationId);
    }

    [Fact]
    public void TwoEnabledPlayingSlots_AreError()
    {
        var slots = new List<ActivitySlot>
        {
            Slot("a", true, ActivityType.Playing, "1"),
            Slot("b", true, ActivityType.Playing, "2"),
        };

        Assert.Contains(ActivityChartValidator.ValidateChart(slots, RpcMode.Multi), i => i.Code == ValidationCodes.MultiplePlaying);
        Assert.Contains(ActivityChartValidator.ValidateChart(slots, RpcMode.Legacy), i => i.Code == ValidationCodes.MultiplePlaying);

        slots[1].Enabled = false;
        Assert.DoesNotContain(ActivityChartValidator.ValidateChart(slots, RpcMode.Multi), i => i.Code == ValidationCodes.MultiplePlaying);
    }

    [Fact]
    public void ValidateSlotForConnect_MatchesOldRules()
    {
        var chart = new List<ActivitySlot>
        {
            Slot("a", true, ActivityType.Playing, "111"),
            Slot("b", true, ActivityType.Watching, "222"),
            Slot("c", false, ActivityType.Listening, "333"),
        };

        Assert.Contains(ActivityChartValidator.ValidateSlotForConnect(null, chart, RpcMode.Multi),
            i => i.Code == ValidationCodes.NoSlots);

        Assert.Contains(ActivityChartValidator.ValidateSlotForConnect(chart[2], chart, RpcMode.Multi),
            i => i.Code == ValidationCodes.DisabledSlot);
        Assert.DoesNotContain(ActivityChartValidator.ValidateSlotForConnect(chart[2], chart, RpcMode.Legacy),
            i => i.Code == ValidationCodes.DisabledSlot);

        var noId = Slot("x", true, ActivityType.Watching, "");
        Assert.Contains(ActivityChartValidator.ValidateSlotForConnect(noId, [noId], RpcMode.Multi),
            i => i.Code == ValidationCodes.Required);

        var dup = Slot("d", true, ActivityType.Competing, "222");
        Assert.Contains(ActivityChartValidator.ValidateSlotForConnect(dup, [.. chart, dup], RpcMode.Multi),
            i => i.Code == ValidationCodes.DuplicateApplicationId);
        Assert.DoesNotContain(ActivityChartValidator.ValidateSlotForConnect(dup, [.. chart, dup], RpcMode.Legacy),
            i => i.Code == ValidationCodes.DuplicateApplicationId);

        var secondPlaying = Slot("e", true, ActivityType.Playing, "444");
        Assert.Contains(ActivityChartValidator.ValidateSlotForConnect(secondPlaying, [.. chart, secondPlaying], RpcMode.Multi),
            i => i.Code == ValidationCodes.MultiplePlaying);

        // Legacy mode counts every other Playing slot, even disabled ones.
        Assert.Contains(ActivityChartValidator.ValidateSlotForConnect(secondPlaying, [.. chart, secondPlaying], RpcMode.Legacy),
            i => i.Code == ValidationCodes.MultiplePlaying);

        Assert.Empty(ActivityChartValidator.ValidateSlotForConnect(chart[0], chart, RpcMode.Multi));
        Assert.Empty(ActivityChartValidator.ValidateSlotForConnect(chart[1], chart, RpcMode.Multi));
    }

    [Fact]
    public void CanEnable_ChecksCapDuplicateAndPlaying()
    {
        var chart = new List<ActivitySlot>
        {
            Slot("a", true, ActivityType.Playing, "111"),
            Slot("b", true, ActivityType.Watching, "222"),
            Slot("c", true, ActivityType.Listening, "333"),
            Slot("d", true, ActivityType.Competing, "444"),
            Slot("e", true, ActivityType.Watching, "555"),
        };

        var sixth = Slot("f", false, ActivityType.Watching, "666");
        Assert.Contains(ActivityChartValidator.CanEnable(sixth, [.. chart, sixth], RpcMode.Multi),
            i => i.Code == ValidationCodes.MaxEnabled);

        chart.RemoveAt(4);
        var dup = Slot("g", false, ActivityType.Watching, "222");
        Assert.Contains(ActivityChartValidator.CanEnable(dup, [.. chart, dup], RpcMode.Multi),
            i => i.Code == ValidationCodes.DuplicateApplicationId);

        var playing = Slot("h", false, ActivityType.Playing, "777");
        Assert.Contains(ActivityChartValidator.CanEnable(playing, [.. chart, playing], RpcMode.Multi),
            i => i.Code == ValidationCodes.MultiplePlaying);

        Assert.Empty(ActivityChartValidator.CanEnable(playing, [.. chart, playing], RpcMode.Legacy));
        Assert.Empty(ActivityChartValidator.CanEnable(sixth, [.. chart, sixth], RpcMode.Legacy));
    }

    [Fact]
    public void EnforceEnabledCapForMulti_KeepsFirstAllowedSlots()
    {
        var slots = new List<ActivitySlot>
        {
            Slot("a", true, ActivityType.Playing, "A"),
            Slot("b", true, ActivityType.Watching, "A"),
            Slot("c", true, ActivityType.Listening, "B"),
            Slot("d", true, ActivityType.Watching, "C"),
            Slot("e", true, ActivityType.Competing, "D"),
            Slot("f", true, ActivityType.Playing, "E"),
            Slot("g", false, ActivityType.Watching, "F"),
        };

        ActivityChartValidator.EnforceEnabledCapForMulti(slots);

        Assert.Equal([true, false, true, true, true, false, false], slots.Select(s => s.Enabled).ToArray());
    }
}
