using MultiCustomRP.Core.Models;
using MultiCustomRP.Core.Storage;
using Xunit;

namespace MultiCustomRP.Core.Tests;

public sealed class PresetFormatTests
{
    // ---------- .cmrp ----------

    [Fact]
    public void Cmrp_FullPreset_RoundTripsWithoutDataLoss()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("full.cmrp");
        var first = TestData.FullSlot("slot-one");
        var second = TestData.FullSlot("slot-two");
        second.Enabled = true;
        second.ApplicationId = "834116350884577280";

        var preset = new MultiSlotPreset
        {
            Version = 1,
            SelectedSlotId = "slot-two",
            MatchDiscordListOrder = true,
            MatchListOrderDelaySeconds = 25m,
            Slots = [StoredPresenceSlot.FromActivitySlot(first), StoredPresenceSlot.FromActivitySlot(second)],
        };

        PresetFile.SaveCmrp(path, preset);
        var loaded = PresetFile.LoadCmrp(path);

        Assert.Equal(1, loaded.Version);
        Assert.Equal("slot-two", loaded.SelectedSlotId);
        Assert.True(loaded.MatchDiscordListOrder);
        Assert.Equal(25m, loaded.MatchListOrderDelaySeconds);
        Assert.Equal(2, loaded.Slots.Length);

        for (int i = 0; i < 2; i++)
        {
            var expected = preset.Slots[i].ToActivitySlot();
            var actual = loaded.Slots[i].ToActivitySlot();
            AssertSameSlot(expected, actual);
        }
    }

    [Fact]
    public void Cmrp_OutputUsesLegacyJavaScriptSerializerShape()
    {
        var preset = new MultiSlotPreset
        {
            SelectedSlotId = "s1",
            MatchDiscordListOrder = false,
            MatchListOrderDelaySeconds = 12m,
            Slots = [StoredPresenceSlot.FromActivitySlot(TestData.FullSlot("s1"))],
        };

        string json = CmrpFormat.Serialize(preset);

        Assert.Contains("\"Version\":1", json);
        Assert.Contains("\"SelectedSlotId\":\"s1\"", json);
        Assert.Contains("\"MatchDiscordListOrder\":false", json);
        Assert.Contains("\"MatchListOrderDelaySeconds\":12", json);
        Assert.Contains("\"Slots\":[{", json);
        Assert.Contains("\"CustomTimestamp\":\"\\/Date(", json);
        Assert.DoesNotContain("ExtensionData", json);
        Assert.DoesNotContain("\n", json);
    }

    [Fact]
    public void Cmrp_LoadsLegacyJsonWithJavaScriptDatesAndKeepsUnknownFields()
    {
        string json = """
        {"Version":1,"SelectedSlotId":"s1","MatchDiscordListOrder":true,"MatchListOrderDelaySeconds":12.5,
         "FutureRootOption":{"a":1},"Slots":[{"SlotId":"s1","Enabled":true,"Label":"Music","ApplicationId":"677226551607033903",
         "Type":2,"Display":1,"Name":"Song","Details":"Artist","PartySize":1,"PartyMax":3,"Timestamps":3,
         "CustomTimestamp":"\/Date(1800000000000)\/","CustomTimestampEndEnabled":false,
         "CustomTimestampEnd":"\/Date(1800003600000)\/","FutureSlotField":["keep","me"],"LargeImageKey":"cover"}]}
        """;

        var preset = CmrpFormat.Deserialize(json);
        var slot = Assert.Single(preset.Slots);

        Assert.Equal("s1", preset.SelectedSlotId);
        Assert.True(preset.MatchDiscordListOrder);
        Assert.Equal(12.5m, preset.MatchListOrderDelaySeconds);
        Assert.NotNull(preset.ExtensionData);
        Assert.True(preset.ExtensionData!.ContainsKey("FutureRootOption"));

        Assert.Equal("677226551607033903", slot.ApplicationId);
        Assert.Equal(2, slot.Type);
        Assert.Equal(1, slot.Display);
        Assert.Equal(1, slot.PartySize);
        Assert.Equal(3, slot.PartyMax);
        Assert.Equal(3, slot.Timestamps);
        Assert.Equal("cover", slot.LargeImageKey);
        Assert.Equal(LegacyDate(1800000000000), slot.CustomTimestamp);
        Assert.Equal(LegacyDate(1800003600000), slot.CustomTimestampEnd);
        Assert.NotNull(slot.ExtensionData);
        Assert.True(slot.ExtensionData!.ContainsKey("FutureSlotField"));

        string again = CmrpFormat.Serialize(preset);
        Assert.Contains("FutureRootOption", again);
        Assert.Contains("FutureSlotField", again);
        Assert.Contains("\"CustomTimestamp\":\"\\/Date(1800000000000)\\/\"", again);
    }

    [Fact]
    public void Cmrp_UnescapedLegacyDateStringLoads()
    {
        string json = """{"Version":1,"SelectedSlotId":"s","Slots":[{"SlotId":"s","CustomTimestamp":"/Date(1800000000000)/","CustomTimestampEnd":"/Date(1800003600000)/"}]}""";

        var preset = CmrpFormat.Deserialize(json);
        Assert.Equal(LegacyDate(1800000000000), preset.Slots[0].CustomTimestamp);
    }

    [Fact]
    public void Cmrp_CorruptJson_ThrowsPresetFormatException()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("bad.cmrp");
        File.WriteAllText(path, "{ not json ]");

        Assert.Throws<PresetFormatException>(() => PresetFile.LoadCmrp(path));
    }

    [Fact]
    public void Cmrp_MissingFile_ThrowsPresetFormatException()
    {
        using var temp = new TempDirectory();
        Assert.Throws<PresetFormatException>(() => PresetFile.LoadCmrp(temp.Combine("missing.cmrp")));
    }

    [Fact]
    public void Cmrp_EmptySlots_LoadChartThrows()
    {
        var preset = CmrpFormat.Deserialize("""{"Version":1,"Slots":[]}""");
        Assert.Throws<PresetFormatException>(() => PresetFile.LoadCmrpChart(preset));
    }

    // ---------- .crp ----------

    [Fact]
    public void Crp_FullPreset_RoundTripsWithoutDataLoss()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("full.crp");
        var slot = TestData.FullSlot();
        slot.Enabled = true;

        PresetFile.SaveCrp(path, CrpPreset.FromActivitySlot(slot));
        var loaded = PresetFile.LoadCrp(path);

        Assert.Equal(slot.ApplicationId, loaded.ID);
        Assert.Equal(slot.Type, loaded.Type);
        Assert.Equal(slot.Display, loaded.Display);
        Assert.Equal(slot.Name, loaded.Name);
        Assert.Equal(slot.Details, loaded.Details);
        Assert.Equal(slot.DetailsUrl, loaded.DetailsURL);
        Assert.Equal(slot.State, loaded.State);
        Assert.Equal(slot.StateUrl, loaded.StateURL);
        Assert.Equal(slot.PartySize, loaded.PartySize);
        Assert.Equal(slot.PartyMax, loaded.PartyMax);
        Assert.Equal(slot.Timestamps, loaded.Timestamps);
        Assert.Equal(slot.CustomTimestamp, loaded.CustomTimestamp);
        Assert.Equal(slot.CustomTimestampEndEnabled, loaded.CustomTimestampEndEnabled);
        Assert.Equal(slot.CustomTimestampEnd, loaded.CustomTimestampEnd);
        Assert.Equal(slot.LargeImageKey, loaded.LargeKey);
        Assert.Equal(slot.LargeImageText, loaded.LargeText);
        Assert.Equal(slot.LargeImageUrl, loaded.LargeURL);
        Assert.Equal(slot.SmallImageKey, loaded.SmallKey);
        Assert.Equal(slot.SmallImageText, loaded.SmallText);
        Assert.Equal(slot.SmallImageUrl, loaded.SmallURL);
        Assert.Equal(slot.Button1Text, loaded.Button1Text);
        Assert.Equal(slot.Button1Url, loaded.Button1URL);
        Assert.Equal(slot.Button2Text, loaded.Button2Text);
        Assert.Equal(slot.Button2Url, loaded.Button2URL);
        Assert.True(loaded.Enabled);
        Assert.True(loaded.EnabledSpecified);

        var converted = loaded.ToActivitySlot(pipe: 4);
        Assert.Equal(slot.ApplicationId, converted.ApplicationId);
        Assert.Equal(4, converted.Pipe);
        Assert.True(converted.Enabled);
        // A .crp file has no label or slot ID; old app uses Name as label and makes a new ID.
        Assert.Equal(slot.Name, converted.Label);
        Assert.NotEqual(slot.SlotId, converted.SlotId);
        AssertSamePresenceFields(slot, converted);
    }

    [Fact]
    public void Crp_LoadsOldXmlWithoutEnabledAndKeepsUnknownElement()
    {
        const string xml = """
        <?xml version="1.0" encoding="utf-8"?>
        <Preset xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
          <ID>834116350884577280</ID>
          <Type>0</Type>
          <Display>1</Display>
          <Name>Old Preset</Name>
          <Details>Old details</Details>
          <DetailsURL>https://example.com/a</DetailsURL>
          <State>Old state</State>
          <StateURL />
          <PartySize>2</PartySize>
          <PartyMax>5</PartyMax>
          <Timestamps>3</Timestamps>
          <CustomTimestamp>2026-01-02T03:04:05</CustomTimestamp>
          <CustomTimestampEndEnabled>false</CustomTimestampEndEnabled>
          <CustomTimestampEnd>2026-01-02T04:05:06</CustomTimestampEnd>
          <LargeKey>lk</LargeKey>
          <LargeText>lt</LargeText>
          <LargeURL />
          <SmallKey />
          <SmallText />
          <SmallURL />
          <Button1Text>Btn</Button1Text>
          <Button1URL>https://example.com/b</Button1URL>
          <Button2Text />
          <Button2URL />
          <FutureField>keep me</FutureField>
        </Preset>
        """;

        var preset = CrpFormat.Deserialize(xml);

        Assert.Equal("834116350884577280", preset.ID);
        Assert.Equal("Old Preset", preset.Name);
        Assert.Equal(2, preset.PartySize);
        Assert.Equal(5, preset.PartyMax);
        Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5), preset.CustomTimestamp);
        Assert.Equal(new DateTime(2026, 1, 2, 4, 5, 6), preset.CustomTimestampEnd);
        Assert.False(preset.EnabledSpecified);
        Assert.False(preset.Enabled);
        Assert.NotNull(preset.ExtraElements);
        Assert.Contains(preset.ExtraElements!, e => e.Name == "FutureField" && e.InnerText == "keep me");

        var slot = preset.ToActivitySlot(pipe: -1);
        Assert.True(slot.Enabled); // no Enabled element = enabled, same as old app
        Assert.Equal("Old Preset", slot.Label);

        // Save and load again: the old meaning (enabled) and unknown element must survive.
        using var temp = new TempDirectory();
        string path = temp.Combine("old.crp");
        CrpFormat.Save(path, preset);
        var reloaded = CrpFormat.Load(path);
        Assert.True(reloaded.ToActivitySlot(-1).Enabled);
        Assert.NotNull(reloaded.ExtraElements);
        Assert.Contains(reloaded.ExtraElements!, e => e.Name == "FutureField" && e.InnerText == "keep me");
    }

    [Fact]
    public void Crp_MissingEnabledCanBeWrittenBackExplicitlyWhenDisabled()
    {
        var slot = TestData.FullSlot();
        slot.Enabled = false;

        string xml = CrpFormat.Serialize(CrpPreset.FromActivitySlot(slot));
        Assert.Contains("<Enabled>false</Enabled>", xml);

        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        var loaded = CrpFormat.Deserialize(stream);
        Assert.False(loaded.ToActivitySlot(-1).Enabled);
    }

    [Fact]
    public void Crp_InvalidXml_ThrowsPresetFormatException()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("bad.crp");
        File.WriteAllText(path, "<NotAPreset><X>1</X></NotAPreset>");

        Assert.Throws<PresetFormatException>(() => PresetFile.LoadCrp(path));
    }

    // ---------- PresetFile facade ----------

    [Fact]
    public void SaveChart_CmrpWithSeveralSlots_LoadChartReturnsAll()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("chart.cmrp");
        var a = TestData.FullSlot("a");
        var b = TestData.FullSlot("b");
        b.Details = "Second";

        PresetFile.SaveChart(path, [a, b], selectedSlotId: "b", matchDiscordListOrder: true, matchListOrderDelaySeconds: 30m);

        var preset = PresetFile.LoadCmrp(path);
        Assert.Equal("b", preset.SelectedSlotId);
        Assert.True(preset.MatchDiscordListOrder);
        Assert.Equal(30m, preset.MatchListOrderDelaySeconds);

        var chart = PresetFile.LoadChart(path);
        Assert.Equal(2, chart.Count);
        Assert.Equal(a.Details, chart[0].Details);
        Assert.Equal("Second", chart[1].Details);
    }

    [Fact]
    public void SaveChart_CrpWithOneSlot_LoadChartReturnsOneSlot()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("single.crp");
        var slot = TestData.FullSlot();

        PresetFile.SaveChart(path, [slot]);

        var chart = PresetFile.LoadChart(path, defaultPipe: 7);
        var loaded = Assert.Single(chart);
        Assert.Equal(7, loaded.Pipe);
        Assert.Equal(slot.Name, loaded.Label);
        AssertSamePresenceFields(slot, loaded);
    }

    [Fact]
    public void SaveChart_CrpWithSeveralSlots_Throws()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("many.crp");

        Assert.Throws<ArgumentException>(() => PresetFile.SaveChart(path, [TestData.FullSlot("a"), TestData.FullSlot("b")]));
    }

    [Fact]
    public void DetectFormat_UnknownExtension_Throws()
    {
        Assert.Throws<PresetFormatException>(() => PresetFile.DetectFormat("file.txt"));
        Assert.Equal(PresetFormat.Cmrp, PresetFile.DetectFormat("A.CMRP"));
        Assert.Equal(PresetFormat.Crp, PresetFile.DetectFormat("a.crp"));
    }

    private static DateTime LegacyDate(long ms) =>
        DateTime.SpecifyKind(DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().DateTime, DateTimeKind.Unspecified);

    private static void AssertSameSlot(ActivitySlot expected, ActivitySlot actual)
    {
        Assert.Equal(expected.SlotId, actual.SlotId);
        Assert.Equal(expected.Enabled, actual.Enabled);
        Assert.Equal(expected.Label, actual.Label);
        Assert.Equal(expected.Pipe, actual.Pipe);
        AssertSamePresenceFields(expected, actual);
    }

    private static void AssertSamePresenceFields(ActivitySlot expected, ActivitySlot actual)
    {
        Assert.Equal(expected.ApplicationId, actual.ApplicationId);
        Assert.Equal(expected.Enabled, actual.Enabled);
        Assert.Equal(expected.Type, actual.Type);
        Assert.Equal(expected.Display, actual.Display);
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.Details, actual.Details);
        Assert.Equal(expected.DetailsUrl, actual.DetailsUrl);
        Assert.Equal(expected.State, actual.State);
        Assert.Equal(expected.StateUrl, actual.StateUrl);
        Assert.Equal(expected.PartySize, actual.PartySize);
        Assert.Equal(expected.PartyMax, actual.PartyMax);
        Assert.Equal(expected.Timestamps, actual.Timestamps);
        Assert.Equal(expected.CustomTimestamp, actual.CustomTimestamp);
        Assert.Equal(expected.CustomTimestampEndEnabled, actual.CustomTimestampEndEnabled);
        Assert.Equal(expected.CustomTimestampEnd, actual.CustomTimestampEnd);
        Assert.Equal(expected.LargeImageKey, actual.LargeImageKey);
        Assert.Equal(expected.LargeImageText, actual.LargeImageText);
        Assert.Equal(expected.LargeImageUrl, actual.LargeImageUrl);
        Assert.Equal(expected.SmallImageKey, actual.SmallImageKey);
        Assert.Equal(expected.SmallImageText, actual.SmallImageText);
        Assert.Equal(expected.SmallImageUrl, actual.SmallImageUrl);
        Assert.Equal(expected.Button1Text, actual.Button1Text);
        Assert.Equal(expected.Button1Url, actual.Button1Url);
        Assert.Equal(expected.Button2Text, actual.Button2Text);
        Assert.Equal(expected.Button2Url, actual.Button2Url);
    }
}
