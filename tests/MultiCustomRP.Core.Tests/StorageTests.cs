using MultiCustomRP.Core.Models;
using MultiCustomRP.Core.Storage;
using Xunit;

namespace MultiCustomRP.Core.Tests;

public sealed class StorageTests
{
    [Fact]
    public void SlotStore_SaveAndLoad_RoundTripsAllFields()
    {
        using var temp = new TempDirectory();
        var paths = new AppPaths(temp.Path);
        var store = new SlotStore(paths);
        var first = TestData.FullSlot("s1");
        var second = TestData.FullSlot("s2");

        store.SaveSlots([first, second], selectedSlotId: "s2", loadedPresetPath: @"C:\presets\a.cmrp");

        Assert.True(store.TryLoad(out var config, out string? error));
        Assert.Null(error);
        Assert.NotNull(config);
        Assert.Equal(1, config!.Version);
        Assert.Equal("s2", config.SelectedSlotId);
        Assert.Equal(@"C:\presets\a.cmrp", config.LoadedPresetPath);
        Assert.Equal(2, config.Slots.Count);

        var slots = SlotStore.ToActivitySlots(config);
        Assert.Equal(first.Details, slots[0].Details);
        Assert.Equal(first.CustomTimestamp, slots[0].CustomTimestamp);
        Assert.Equal(first.CustomTimestampEnd, slots[0].CustomTimestampEnd);
        Assert.Equal(second.ApplicationId, slots[1].ApplicationId);
        Assert.Equal(second.Label, slots[1].Label);
    }

    [Fact]
    public void SlotStore_MissingFile_ReturnsFalseWithoutError()
    {
        using var temp = new TempDirectory();
        var store = new SlotStore(new AppPaths(temp.Path));

        Assert.False(store.Exists);
        Assert.False(store.TryLoad(out var config, out string? error));
        Assert.Null(config);
        Assert.Null(error);
    }

    [Fact]
    public void SlotStore_CorruptFile_ReturnsFalseWithError()
    {
        using var temp = new TempDirectory();
        var paths = new AppPaths(temp.Path);
        Directory.CreateDirectory(temp.Path);
        File.WriteAllText(paths.SlotsFile, "{ broken");
        var store = new SlotStore(paths);

        Assert.False(store.TryLoad(out var config, out string? error));
        Assert.Null(config);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void SlotStore_LoadsOldMultiRpSlotsFileWithJavaScriptDatesAndKeepsUnknownFields()
    {
        using var temp = new TempDirectory();
        string path = temp.Combine("multi-RP-slots.json");
        File.WriteAllText(path, """
        {"Version":1,"SelectedSlotId":"s1","LoadedPresetPath":"C:\\p\\a.cmrp","FutureRoot":true,
         "Slots":[{"SlotId":"s1","Enabled":true,"Label":"A","ApplicationId":"123","Type":2,"Display":1,
         "Name":"N","Details":"D","DetailsUrl":"u","State":"S","StateUrl":"su","PartySize":1,"PartyMax":2,
         "Timestamps":4,"CustomTimestamp":"\/Date(1800000000000)\/","CustomTimestampEndEnabled":true,
         "CustomTimestampEnd":"\/Date(1800003600000)\/","LargeImageKey":"lk","LargeImageText":"lt",
         "LargeImageUrl":"lu","SmallImageKey":"sk","SmallImageText":"st","SmallImageUrl":"su",
         "Button1Text":"b1","Button1Url":"u1","Button2Text":"b2","Button2Url":"u2","FutureSlot":"x"}]}
        """);

        Assert.True(SlotStore.TryLoadFile(path, out var config, out string? error));
        Assert.Null(error);
        var slot = Assert.Single(config!.Slots);
        Assert.Equal("s1", config.SelectedSlotId);
        Assert.Equal(@"C:\p\a.cmrp", config.LoadedPresetPath);
        Assert.Equal(2, slot.Type);
        Assert.Equal(1, slot.Display);
        Assert.Equal(1, slot.PartySize);
        Assert.Equal(2, slot.PartyMax);
        Assert.Equal(4, slot.Timestamps);
        Assert.Equal(DateTime.SpecifyKind(DateTimeOffset.FromUnixTimeMilliseconds(1800000000000).ToLocalTime().DateTime, DateTimeKind.Unspecified), slot.CustomTimestamp);
        Assert.True(slot.ExtensionData!.ContainsKey("FutureSlot"));
        Assert.True(config.ExtensionData!.ContainsKey("FutureRoot"));

        // Saving through the store must write the unknown fields back.
        string saved = CmrpFormat.Serialize(new MultiSlotPreset { Slots = [slot] });
        Assert.Contains("FutureSlot", saved);
    }

    [Fact]
    public void SettingsStore_MissingFile_ReturnsDefaults()
    {
        using var temp = new TempDirectory();
        var store = new SettingsStore(new AppPaths(temp.Path));

        var settings = store.Load(out string? error);

        Assert.Null(error);
        Assert.True(settings.Language is "ar" or "en"); // default depends on PC language
        Assert.Equal((int)RpcMode.Multi, settings.MultiSlotRpcMode);
        Assert.True(settings.DarkMode);
        Assert.Equal(12m, settings.MatchListOrderDelaySeconds);
        Assert.Equal(5m, settings.AlternatingPresetsIntervalMinutes);
        Assert.NotEqual("auto", settings.Language);
    }

    [Fact]
    public void SettingsStore_SaveAndLoad_RoundTripsAndNormalizes()
    {
        using var temp = new TempDirectory();
        var paths = new AppPaths(temp.Path);
        var store = new SettingsStore(paths);

        var settings = new AppSettings
        {
            Language = "EN",
            DarkMode = false,
            StartMinimized = true,
            RunOnStartup = false,
            Autoconnect = false,
            WasConnected = true,
            Pipe = 4,
            MultiSlotRpcMode = 1, // removed helper mode -> Multi
            MatchDiscordListOrder = true,
            MatchListOrderDelaySeconds = 999m, // clamp to 300
            AlternatingPresetsEnabled = true,
            AlternatingPresetsFolder = @"C:\presets",
            AlternatingPresetsUseCmrp = false,
            AlternatingPresetsIntervalMinutes = 0m,
            AlternatingPresetsIntervalSeconds = 3m, // below 5 with 0 minutes -> 5
            CyclingPresetsMode = 1, // forced to 0 for .crp
            ReduceMotion = true,
        };

        store.Save(settings);
        var loaded = store.Load(out string? error);

        Assert.Null(error);
        Assert.Equal("en", loaded.Language);
        Assert.False(loaded.DarkMode);
        Assert.True(loaded.StartMinimized);
        Assert.False(loaded.RunOnStartup);
        Assert.False(loaded.Autoconnect);
        Assert.True(loaded.WasConnected);
        Assert.Equal(4, loaded.Pipe);
        Assert.Equal((int)RpcMode.Multi, loaded.MultiSlotRpcMode);
        Assert.True(loaded.MatchDiscordListOrder);
        Assert.Equal(300m, loaded.MatchListOrderDelaySeconds);
        Assert.True(loaded.AlternatingPresetsEnabled);
        Assert.Equal(@"C:\presets", loaded.AlternatingPresetsFolder);
        Assert.False(loaded.AlternatingPresetsUseCmrp);
        Assert.Equal(0m, loaded.AlternatingPresetsIntervalMinutes);
        Assert.Equal(5m, loaded.AlternatingPresetsIntervalSeconds);
        Assert.Equal(0, loaded.CyclingPresetsMode);
        Assert.True(loaded.ReduceMotion);
    }

    [Fact]
    public void SettingsStore_CorruptFile_ReturnsFalseWithError()
    {
        using var temp = new TempDirectory();
        var paths = new AppPaths(temp.Path);
        Directory.CreateDirectory(temp.Path);
        File.WriteAllText(paths.SettingsFile, "not json");
        var store = new SettingsStore(paths);

        Assert.False(store.TryLoad(out var settings, out string? error));
        Assert.Null(settings);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData(0, 0, 5, 0)]
    [InlineData(0, 3, 0, 5)]
    [InlineData(0, 5, 0, 5)]
    [InlineData(3, 0, 3, 0)]
    [InlineData(2000, 99, 1440, 59)]
    [InlineData(-5, -2, 5, 0)]
    public void AppSettings_IntervalNormalization_MatchesOldLimits(int minutes, int seconds, int expectedMinutes, int expectedSeconds)
    {
        var settings = new AppSettings
        {
            AlternatingPresetsIntervalMinutes = minutes,
            AlternatingPresetsIntervalSeconds = seconds,
        };

        settings.Normalize();

        Assert.Equal(expectedMinutes, settings.AlternatingPresetsIntervalMinutes);
        Assert.Equal(expectedSeconds, settings.AlternatingPresetsIntervalSeconds);
    }

    [Theory]
    [InlineData("ar", "ar")]
    [InlineData("ar-SA", "ar")]
    [InlineData("en", "en")]
    [InlineData("en-US", "en")]
    [InlineData("auto", null)]
    [InlineData("fr", null)]
    [InlineData("", null)]
    public void AppSettings_LanguageNormalization_OnlyArabicOrEnglish(string input, string? expected)
    {
        string actual = AppSettings.NormalizeLanguage(input);
        if (expected is null)
            Assert.True(actual is "ar" or "en");
        else
            Assert.Equal(expected, actual);
    }
}
