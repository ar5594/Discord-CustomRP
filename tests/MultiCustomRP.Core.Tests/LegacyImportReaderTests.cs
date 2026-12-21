using System.Security.Cryptography;
using System.Text;
using MultiCustomRP.Core.Legacy;
using MultiCustomRP.Core.Models;
using Xunit;

namespace MultiCustomRP.Core.Tests;

public sealed class LegacyImportReaderTests
{
    private static string UserConfig(string settingsXml)
    {
        return $"""
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
            <userSettings>
                <CustomRPC.Properties.Settings>
        {settingsXml}
                </CustomRPC.Properties.Settings>
            </userSettings>
        </configuration>
        """;
    }

    private static string Setting(string name, string value) =>
        $"""            <setting name="{name}" serializeAs="String"><value>{value}</value></setting>""";

    private static string CreateOldUserConfig(TempDirectory temp, params (string Name, string Value)[] settings)
    {
        string folder = temp.Combine("maximmax42", "CustomRP.exe_Url_testhash", "1.0.0.0");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "user.config");
        string xml = UserConfig(string.Join("\n", settings.Select(s => Setting(s.Name, s.Value))));
        File.WriteAllText(path, xml, new UTF8Encoding(false));
        return path;
    }

    [Fact]
    public void Read_SlotsFileAndUserConfig_MapsEverythingAndDoesNotModifyOldFiles()
    {
        using var temp = new TempDirectory();
        string userConfigPath = CreateOldUserConfig(temp,
            ("id", "123456789012345678"),
            ("type", "2"),
            ("display", "1"),
            ("name", "My Music"),
            ("details", "Song details"),
            ("detailsURL", ""),
            ("state", "Artist"),
            ("stateURL", ""),
            ("partySize", "0"),
            ("partyMax", "0"),
            ("timestamps", "3"),
            ("customTimestamp", "12/21/2026 21:41:10"),
            ("customTimestampEndEnabled", "False"),
            ("customTimestampEnd", "12/21/2026 21:41:10"),
            ("largeKey", "cover"),
            ("largeText", ""),
            ("largeURL", ""),
            ("smallKey", ""),
            ("smallText", ""),
            ("smallURL", ""),
            ("button1Text", ""),
            ("button1URL", ""),
            ("button2Text", ""),
            ("button2URL", ""),
            ("darkMode", "False"),
            ("startMinimized", "True"),
            ("runOnStartup", "False"),
            ("autoconnect", "False"),
            ("wasConnected", "True"),
            ("language", "ar"),
            ("pipe", "3"),
            ("multiSlotRpcMode", "2"),
            ("matchDiscordListOrder", "True"),
            ("matchListOrderDelaySeconds", "25"),
            ("alternatingPresetsEnabled", "True"),
            ("alternatingPresetsFolder", @"C:\presets"),
            ("alternatingPresetsUseCmrp", "False"),
            ("alternatingPresetsIntervalMinutes", "0"),
            ("alternatingPresetsIntervalSeconds", "3"),
            ("cyclingPresetsMode", "1"),
            ("checkUpdates", "True"),
            ("analytics", "True"),
            ("analyticsAskedConsent", "True"));

        string configDir = Path.GetDirectoryName(userConfigPath)!;
        string slotsPath = Path.Combine(configDir, "multi-RP-slots.json");
        string slotsJson = """
        {"Version":1,"SelectedSlotId":"s2","LoadedPresetPath":"C:\\presets\\active.cmrp",
         "Slots":[
          {"SlotId":"s1","Enabled":true,"Label":"First","ApplicationId":"","Type":0,"Display":0,"Name":"N1",
           "Details":"D1","State":"S1","PartySize":1,"PartyMax":4,"Timestamps":0,
           "CustomTimestamp":"\/Date(1800000000000)\/","CustomTimestampEndEnabled":false,
           "CustomTimestampEnd":"\/Date(1800000000000)\/","FutureSlotField":"keep"},
          {"SlotId":"s2","Enabled":false,"Label":"Second","ApplicationId":"834116350884577280","Type":1,"Display":2,
           "Name":"N2","Details":"D2","State":"S2","PartySize":0,"PartyMax":0,"Timestamps":4,
           "CustomTimestamp":"\/Date(1800003600000)\/","CustomTimestampEndEnabled":true,
           "CustomTimestampEnd":"\/Date(1800007200000)\/","LargeImageKey":"img","Button1Text":"Open","Button1Url":"https://example.com"}
         ]}
        """;
        File.WriteAllText(slotsPath, slotsJson, new UTF8Encoding(false));

        var before = SnapshotFiles(temp.Path);

        var data = new LegacyImportReader(temp.Path).Read();

        // Files are untouched (content hash, size and timestamp).
        Assert.Equal(before, SnapshotFiles(temp.Path));

        Assert.True(data.HasLegacySettings);
        Assert.True(data.HasLegacyActivityData);
        Assert.Equal(userConfigPath, data.UserConfigPath);
        Assert.Equal(slotsPath, data.SlotsFilePath);
        Assert.Equal("s2", data.SelectedSlotId);
        Assert.Equal(@"C:\presets\active.cmrp", data.LoadedPresetPath);

        // Settings mapping.
        var s = data.Settings;
        Assert.Equal("ar", s.Language);
        Assert.False(s.DarkMode);
        Assert.True(s.StartMinimized);
        Assert.False(s.RunOnStartup);
        Assert.False(s.Autoconnect);
        Assert.True(s.WasConnected);
        Assert.Equal(3, s.Pipe);
        Assert.Equal((int)RpcMode.Multi, s.MultiSlotRpcMode);
        Assert.True(s.MatchDiscordListOrder);
        Assert.Equal(25m, s.MatchListOrderDelaySeconds);
        Assert.True(s.AlternatingPresetsEnabled);
        Assert.Equal(@"C:\presets", s.AlternatingPresetsFolder);
        Assert.False(s.AlternatingPresetsUseCmrp);
        Assert.Equal(0m, s.AlternatingPresetsIntervalMinutes);
        Assert.Equal(5m, s.AlternatingPresetsIntervalSeconds); // 0 minutes + 3 seconds -> 5 seconds
        Assert.Equal(0, s.CyclingPresetsMode); // .crp only allows Slot Swap

        // Raw settings keep everything, including old settings the new app does not use.
        Assert.Equal("True", data.RawSettings["checkUpdates"]);
        Assert.Equal("True", data.RawSettings["analytics"]);
        Assert.Equal("My Music", data.RawSettings["name"]);

        // Slots.
        Assert.Equal(2, data.Slots.Count);
        Assert.Equal("First", data.Slots[0].Label);
        Assert.Equal("123456789012345678", data.Slots[0].ApplicationId); // backfilled from user.config id
        Assert.Equal("N1", data.Slots[0].Name);
        Assert.Equal("D1", data.Slots[0].Details);
        Assert.Equal(1, data.Slots[0].PartySize);
        Assert.Equal(4, data.Slots[0].PartyMax);
        Assert.True(data.Slots[0].Enabled);

        Assert.Equal("Second", data.Slots[1].Label);
        Assert.Equal("834116350884577280", data.Slots[1].ApplicationId);
        Assert.Equal(1, data.Slots[1].Type);
        Assert.Equal(2, data.Slots[1].Display);
        Assert.False(data.Slots[1].Enabled);
        Assert.Equal(4, data.Slots[1].Timestamps);
        Assert.Equal("img", data.Slots[1].LargeImageKey);
        Assert.Equal("Open", data.Slots[1].Button1Text);
        Assert.Equal("https://example.com", data.Slots[1].Button1Url);

        Assert.NotEmpty(data.Notes);
    }

    [Fact]
    public void Read_NoSlotsFile_BuildsSingleActivityFromLegacyUserConfig()
    {
        using var temp = new TempDirectory();
        CreateOldUserConfig(temp,
            ("id", "896771305108553788"),
            ("type", "2"),
            ("display", "1"),
            ("name", "Watching me"),
            ("details", "Details from legacy"),
            ("state", "State from legacy"),
            ("partySize", "2"),
            ("partyMax", "5"),
            ("timestamps", "3"),
            ("customTimestamp", "12/21/2026 21:41:10"),
            ("customTimestampEndEnabled", "True"),
            ("customTimestampEnd", "12/22/2026 21:41:10"),
            ("largeKey", "cover"),
            ("largeText", "Large text"),
            ("button1Text", "Site"),
            ("button1URL", "https://example.com"),
            ("pipe", "-1"),
            ("language", "auto"),
            ("darkMode", "True"));

        var data = new LegacyImportReader(temp.Path).Read();

        Assert.True(data.HasLegacyActivityData);
        Assert.Null(data.SlotsFilePath);
        var slot = Assert.Single(data.Slots);
        Assert.Equal("Watching me", slot.Label);
        Assert.Equal("896771305108553788", slot.ApplicationId);
        Assert.Equal(2, slot.Type);
        Assert.Equal(1, slot.Display);
        Assert.Equal("Watching me", slot.Name);
        Assert.Equal("Details from legacy", slot.Details);
        Assert.Equal("State from legacy", slot.State);
        Assert.Equal(2, slot.PartySize);
        Assert.Equal(5, slot.PartyMax);
        Assert.Equal(3, slot.Timestamps);
        Assert.Equal(new DateTime(2026, 12, 21, 21, 41, 10), slot.CustomTimestamp);
        Assert.True(slot.CustomTimestampEndEnabled);
        Assert.Equal(new DateTime(2026, 12, 22, 21, 41, 10), slot.CustomTimestampEnd);
        Assert.Equal("cover", slot.LargeImageKey);
        Assert.Equal("Site", slot.Button1Text);
        Assert.True(slot.Enabled);
        Assert.Equal(-1, slot.Pipe);
        Assert.Equal(data.SelectedSlotId, slot.SlotId);
        Assert.Contains(data.Notes, n => n.Contains("Built one activity", StringComparison.Ordinal));

        // Unknown/unsupported old language "auto" maps to a supported language.
        Assert.True(data.Settings.Language is "ar" or "en");
    }

    [Fact]
    public void Read_StartMinimizedAbsent_KeepsLegacyDefaultsOnBlankConfigFields()
    {
        using var temp = new TempDirectory();
        CreateOldUserConfig(temp,
            ("id", "123"),
            ("name", ""),
            ("details", ""),
            ("state", ""),
            ("type", "0"),
            ("display", "0"));

        var data = new LegacyImportReader(temp.Path).Read();

        var slot = Assert.Single(data.Slots);
        Assert.Equal("Activity 1", slot.Label); // empty name -> default label
        Assert.False(data.Settings.StartMinimized);
        Assert.True(data.Settings.RunOnStartup);
        Assert.True(data.Settings.Autoconnect);
        Assert.True(data.Settings.DarkMode);
    }

    [Fact]
    public void Read_DefaultOnlyConfig_ImportsSettingsButNoActivities()
    {
        using var temp = new TempDirectory();
        CreateOldUserConfig(temp,
            ("darkMode", "True"),
            ("startMinimized", "False"),
            ("language", "en"),
            ("pipe", "-1"),
            ("analytics", "True"));

        var data = new LegacyImportReader(temp.Path).Read();

        Assert.True(data.HasLegacySettings);
        Assert.False(data.HasLegacyActivityData);
        Assert.Empty(data.Slots);
        Assert.Equal("en", data.Settings.Language);
        Assert.Contains(data.Notes, n => n.Contains("No saved activities", StringComparison.Ordinal));
    }

    [Fact]
    public void Read_NothingOnDisk_ReturnsEmptyResultWithoutErrors()
    {
        using var temp = new TempDirectory();

        var data = new LegacyImportReader(temp.Path).Read();

        Assert.False(data.HasLegacySettings);
        Assert.False(data.HasLegacyActivityData);
        Assert.Empty(data.Slots);
        Assert.Empty(data.RawSettings);
        Assert.Null(data.UserConfigPath);
        Assert.Null(data.SlotsFilePath);
        Assert.NotEmpty(data.Notes);
        Assert.NotNull(data.Settings);
    }

    [Fact]
    public void Read_FindsLegacyCustomRpPresenceSlotsInLocalAppData()
    {
        using var temp = new TempDirectory();
        string legacyDir = temp.Combine("CustomRP");
        Directory.CreateDirectory(legacyDir);
        File.WriteAllText(Path.Combine(legacyDir, "presence-slots.json"), """
        {"Version":1,"SelectedSlotId":"old","LoadedPresetPath":"",
         "Slots":[{"SlotId":"old","Enabled":true,"Label":"Old slot","ApplicationId":"111","Name":"Old"}]}
        """);

        var data = new LegacyImportReader(temp.Path).Read();

        Assert.True(data.HasLegacyActivityData);
        Assert.Equal(Path.Combine(legacyDir, "presence-slots.json"), data.SlotsFilePath);
        var slot = Assert.Single(data.Slots);
        Assert.Equal("Old slot", slot.Label);
        Assert.Equal("111", slot.ApplicationId);
        Assert.True(slot.Enabled);
    }

    [Fact]
    public void Read_FindsPresenceSlotsInOldProgramDirectory()
    {
        using var temp = new TempDirectory();
        string local = temp.Combine("local");
        string program = temp.Combine("program");
        Directory.CreateDirectory(local);
        Directory.CreateDirectory(program);
        File.WriteAllText(Path.Combine(program, "presence-slots.json"), """
        {"Version":1,"SelectedSlotId":"p","LoadedPresetPath":"",
         "Slots":[{"SlotId":"p","Enabled":false,"Label":"Portable","ApplicationId":"222","Name":"P"}]}
        """);

        var data = new LegacyImportReader(local, oldProgramDirectory: program).Read();

        Assert.True(data.HasLegacyActivityData);
        Assert.Equal(Path.Combine(program, "presence-slots.json"), data.SlotsFilePath);
        var slot = Assert.Single(data.Slots);
        Assert.Equal("Portable", slot.Label);
        Assert.Equal("222", slot.ApplicationId);
        Assert.False(slot.Enabled);
    }

    [Fact]
    public void Read_CorruptSlotsFile_FallsBackToUserConfigActivity()
    {
        using var temp = new TempDirectory();
        string userConfigPath = CreateOldUserConfig(temp,
            ("id", "555"),
            ("name", "Fallback Name"),
            ("details", "Fallback Details"));
        string slotsPath = Path.Combine(Path.GetDirectoryName(userConfigPath)!, "multi-RP-slots.json");
        File.WriteAllText(slotsPath, "{ broken json");

        var data = new LegacyImportReader(temp.Path).Read();

        Assert.True(data.HasLegacyActivityData);
        var slot = Assert.Single(data.Slots);
        Assert.Equal("555", slot.ApplicationId);
        Assert.Equal("Fallback Name", slot.Label);
        Assert.Equal("Fallback Details", slot.Details);
        Assert.Contains(data.Notes, n => n.Contains("Could not read", StringComparison.Ordinal));
    }

    private static Dictionary<string, string> SnapshotFiles(string root)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var info = new FileInfo(file);
            string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
            result[file] = $"{hash}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
        }

        return result;
    }
}
