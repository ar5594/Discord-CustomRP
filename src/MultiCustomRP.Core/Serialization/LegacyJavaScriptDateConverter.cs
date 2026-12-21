using System.Globalization;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace MultiCustomRP.Core.Serialization;

/// <summary>
/// Reads and writes dates the way the old app did (JavaScriptSerializer):
/// <c>"\/Date(1234567890000)\/"</c> with UTC milliseconds. Also accepts ISO text.
/// The result is local wall-clock time with Kind Unspecified, which is what the
/// old date pickers stored in CustomTimestamp and CustomTimestampEnd.
/// </summary>
public sealed partial class LegacyJavaScriptDateConverter : JsonConverter<DateTime>
{
    [GeneratedRegex(@"^/?Date\((-?\d+)(?:[+-]\d{4})?\)/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DateRegex();

    public override void WriteJson(JsonWriter writer, DateTime value, JsonSerializer serializer)
    {
        long ms = ToUnixMilliseconds(value);
        writer.WriteRawValue("\"\\/Date(" + ms.ToString(CultureInfo.InvariantCulture) + ")\\/\"");
    }

    public override DateTime ReadJson(JsonReader reader, Type objectType, DateTime existingValue, bool hasExistingValue, JsonSerializer serializer)
    {
        switch (reader.TokenType)
        {
            case JsonToken.Date:
                return reader.Value is DateTime dt ? NormalizeDateTime(dt) : existingValue;
            case JsonToken.Integer:
                return FromUnixMilliseconds(Convert.ToInt64(reader.Value, CultureInfo.InvariantCulture));
            case JsonToken.Null:
                return existingValue;
            case JsonToken.String:
                return ParseString((string?)reader.Value ?? "", existingValue);
            default:
                throw new JsonSerializationException($"Unexpected token {reader.TokenType} when reading a preset date.");
        }
    }

    public static string Format(DateTime value) =>
        "\\/Date(" + ToUnixMilliseconds(value).ToString(CultureInfo.InvariantCulture) + ")\\/";

    public static long ToUnixMilliseconds(DateTime value)
    {
        // Unspecified values are wall-clock local time, as chosen in the old app's date picker.
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Local).ToUniversalTime(),
        };
        return new DateTimeOffset(utc).ToUnixTimeMilliseconds();
    }

    public static DateTime FromUnixMilliseconds(long ms)
    {
        var local = DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime().DateTime;
        return DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
    }

    private static DateTime ParseString(string text, DateTime fallback)
    {
        string trimmed = text.Trim();
        if (trimmed.Length == 0)
            return fallback;

        var match = DateRegex().Match(trimmed.Replace("\\/", "/", StringComparison.Ordinal));
        if (match.Success)
        {
            long ms = long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            return FromUnixMilliseconds(ms);
        }

        if (DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var iso))
            return NormalizeDateTime(iso);

        if (DateTime.TryParse(trimmed, CultureInfo.CurrentCulture, DateTimeStyles.None, out var local))
            return DateTime.SpecifyKind(local, DateTimeKind.Unspecified);

        throw new JsonSerializationException($"Invalid date value '{text}'.");
    }

    private static DateTime NormalizeDateTime(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => DateTime.SpecifyKind(value.ToLocalTime(), DateTimeKind.Unspecified),
        DateTimeKind.Local => DateTime.SpecifyKind(value, DateTimeKind.Unspecified),
        _ => value,
    };
}
