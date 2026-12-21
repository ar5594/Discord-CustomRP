using MultiCustomRP.Core.Validation;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MultiCustomRP.Core.Models;

/// <summary>
/// App settings for Multi-CustomRP. Update checks, telemetry and AppCenter do not exist
/// in this app. Unknown JSON properties are kept in <see cref="ExtensionData"/>.
/// </summary>
[Serializable]
public sealed class AppSettings
{
    /// <summary>UI language: "ar" or "en".</summary>
    public string Language { get; set; } = DefaultLanguage();

    /// <summary>True = dark theme, false = light theme.</summary>
    public bool DarkMode { get; set; } = true;

    public bool StartMinimized { get; set; }
    public bool RunOnStartup { get; set; } = true;
    public bool Autoconnect { get; set; } = true;
    public bool WasConnected { get; set; }

    /// <summary>-1 = default pipe, otherwise a Discord pipe number.</summary>
    public int Pipe { get; set; } = -1;

    /// <summary>0 = Legacy, 2 = Multi-RP (fake PID per activity). Raw value 1 counts as Multi-RP.</summary>
    public int MultiSlotRpcMode { get; set; } = (int)RpcMode.Multi;

    public bool MatchDiscordListOrder { get; set; }
    public decimal MatchListOrderDelaySeconds { get; set; } = 12;

    public bool AlternatingPresetsEnabled { get; set; }
    public string AlternatingPresetsFolder { get; set; } = "";
    public bool AlternatingPresetsUseCmrp { get; set; } = true;
    public decimal AlternatingPresetsIntervalMinutes { get; set; } = 5;
    public decimal AlternatingPresetsIntervalSeconds { get; set; }

    /// <summary>0 = Slot Swap, 1 = Preset Swap (.cmrp only).</summary>
    public int CyclingPresetsMode { get; set; } = 1;

    /// <summary>Reduce UI animations (accessibility / comfort setting).</summary>
    public bool ReduceMotion { get; set; }

    [JsonExtensionData]
    public IDictionary<string, JToken>? ExtensionData { get; set; }

    public RpcMode RpcMode
    {
        get => Models.RpcModeExtensions.FromLegacyValue(MultiSlotRpcMode);
        set => MultiSlotRpcMode = (int)value;
    }

    public static string DefaultLanguage() =>
        System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar" ? "ar" : "en";

    public static string NormalizeLanguage(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
            return DefaultLanguage();

        string value = language.Trim().ToLowerInvariant();
        if (value.StartsWith("ar", StringComparison.Ordinal))
            return "ar";
        if (value.StartsWith("en", StringComparison.Ordinal))
            return "en";
        return DefaultLanguage();
    }

    /// <summary>Applies the same limits the old settings window enforced.</summary>
    public void Normalize()
    {
        Language = NormalizeLanguage(Language);

        MultiSlotRpcMode = MultiSlotRpcMode == (int)RpcMode.Legacy ? (int)RpcMode.Legacy : (int)RpcMode.Multi;

        MatchListOrderDelaySeconds = Math.Clamp(
            MatchListOrderDelaySeconds,
            FieldLimits.MatchListOrderDelayMinSeconds,
            FieldLimits.MatchListOrderDelayMaxSeconds);

        AlternatingPresetsFolder ??= "";

        decimal minutes = Math.Clamp(AlternatingPresetsIntervalMinutes, 0, FieldLimits.CycleIntervalMaxMinutes);
        decimal seconds = Math.Clamp(AlternatingPresetsIntervalSeconds, 0, FieldLimits.CycleIntervalMaxSeconds);
        if (minutes == 0 && seconds == 0)
        {
            minutes = 5;
            seconds = 0;
        }
        else if (minutes == 0 && seconds < 5)
        {
            seconds = 5;
        }

        AlternatingPresetsIntervalMinutes = minutes;
        AlternatingPresetsIntervalSeconds = seconds;

        CyclingPresetsMode = CyclingPresetsMode == 0 ? 0 : 1;
        if (!AlternatingPresetsUseCmrp)
            CyclingPresetsMode = 0;
    }

    public AppSettings Copy() => new()
    {
        Language = Language,
        DarkMode = DarkMode,
        StartMinimized = StartMinimized,
        RunOnStartup = RunOnStartup,
        Autoconnect = Autoconnect,
        WasConnected = WasConnected,
        Pipe = Pipe,
        MultiSlotRpcMode = MultiSlotRpcMode,
        MatchDiscordListOrder = MatchDiscordListOrder,
        MatchListOrderDelaySeconds = MatchListOrderDelaySeconds,
        AlternatingPresetsEnabled = AlternatingPresetsEnabled,
        AlternatingPresetsFolder = AlternatingPresetsFolder,
        AlternatingPresetsUseCmrp = AlternatingPresetsUseCmrp,
        AlternatingPresetsIntervalMinutes = AlternatingPresetsIntervalMinutes,
        AlternatingPresetsIntervalSeconds = AlternatingPresetsIntervalSeconds,
        CyclingPresetsMode = CyclingPresetsMode,
        ReduceMotion = ReduceMotion,
    };
}
