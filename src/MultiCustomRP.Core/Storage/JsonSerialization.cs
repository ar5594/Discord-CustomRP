using Newtonsoft.Json;

namespace MultiCustomRP.Core.Storage;

internal static class JsonSerialization
{
    /// <summary>Settings for .cmrp: compact output, same shape as the old JavaScriptSerializer.</summary>
    public static JsonSerializerSettings CreatePresetSettings() => new()
    {
        Formatting = Formatting.None,
        DateParseHandling = DateParseHandling.None,
    };

    /// <summary>Settings for slots.json / settings.json: readable output, dates handled by converters.</summary>
    public static JsonSerializerSettings CreateFileSettings() => new()
    {
        Formatting = Formatting.Indented,
        DateParseHandling = DateParseHandling.None,
        DateTimeZoneHandling = DateTimeZoneHandling.RoundtripKind,
    };
}
