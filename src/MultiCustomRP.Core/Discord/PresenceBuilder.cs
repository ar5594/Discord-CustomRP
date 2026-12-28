using System.Text.RegularExpressions;
using DiscordRPC;
using MultiCustomRP.Core.Models;
using MultiCustomRP.Core.Validation;
using DButton = DiscordRPC.Button;

namespace MultiCustomRP.Core.Discord;

/// <summary>Fixed time values for one presence build. Tests can supply fixed values.</summary>
public sealed class PresenceBuildContext
{
    public DateTime TimestampConnectedUtc { get; init; } = DateTime.UtcNow;
    public DateTime TimestampStartedUtc { get; init; } = DateTime.UtcNow;
    public DateTime UtcNow { get; init; } = DateTime.UtcNow;
    public DateTime LocalNow { get; init; } = DateTime.Now;

    public static PresenceBuildContext Now() => new()
    {
        TimestampConnectedUtc = DateTime.UtcNow,
        TimestampStartedUtc = DateTime.UtcNow,
        UtcNow = DateTime.UtcNow,
        LocalNow = DateTime.Now,
    };
}

public static class PresenceBuildErrors
{
    /// <summary>Same text as the old Strings.errorInvalidImageURL.</summary>
    public const string InvalidImageUrl = "The image URL is too long!";
    /// <summary>Same text as the old Strings.errorInvalidURL.</summary>
    public const string InvalidUrl = "Invalid URL specified for button(s) or the text is too long!";
    public const string InvalidTimestamp = "Invalid custom timestamp.";
}

/// <summary>
/// Builds a Discord RichPresence from an activity using the old CustomRP rules:
/// leading-space normalisation, URL processing and truncation, Discord CDN image
/// links proxied through customrp.xyz, timestamps, and up to two buttons.
/// Like the old builder it writes trimmed/processed URLs back into the slot.
/// </summary>
public static partial class PresenceBuilder
{
    private const string U00A0 = "\u00A0";
    private const string U200B = "\u200B";

    public sealed class BuildResult
    {
        public bool Success { get; set; }
        public RichPresence? Presence { get; set; }
        public List<DButton> Buttons { get; set; } = [];
        public string ErrorMessage { get; set; } = "";
        /// <summary>"Large" or "Small" when an image URL is too long for Discord.</summary>
        public string ImageErrorField { get; set; } = "";
        public bool NeedsLocalTimeTimer { get; set; }
    }

    [GeneratedRegex(@"//((cdn)|(media))\.discordapp\.((com)|(net))/")]
    private static partial Regex DiscordCdnRegex();

    public static BuildResult Build(ActivitySlot slot, PresenceBuildContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(slot);

        context ??= PresenceBuildContext.Now();
        var result = new BuildResult();

        string details = NormalizeLeadingSpace(slot.Details);
        string state = NormalizeLeadingSpace(slot.State);
        // DiscordRPC accepts at most 256 characters for the custom activity name.
        string name = (slot.Name ?? "").Trim();
        if (name.Length > FieldLimits.Name)
            name = name.Substring(0, FieldLimits.Name);

        if (slot.PartySize > slot.PartyMax)
            slot.PartyMax = slot.PartySize;

        slot.DetailsUrl = (slot.DetailsUrl ?? "").Trim();
        slot.StateUrl = (slot.StateUrl ?? "").Trim();
        slot.LargeImageKey = (slot.LargeImageKey ?? "").Trim();
        slot.LargeImageUrl = (slot.LargeImageUrl ?? "").Trim();
        slot.SmallImageKey = (slot.SmallImageKey ?? "").Trim();
        slot.SmallImageUrl = (slot.SmallImageUrl ?? "").Trim();
        slot.Button1Url = (slot.Button1Url ?? "").Trim();
        slot.Button2Url = (slot.Button2Url ?? "").Trim();

        var rp = new RichPresence
        {
            Name = name,
            Type = slot.Type >= 0 ? slot.ActivityType : ActivityType.Playing,
            StatusDisplay = slot.StatusDisplay,
            Details = details,
            State = state,
            Party = new Party
            {
                ID = (slot.PartySize > 0 && slot.PartyMax > 0) ? "CustomRP" : "",
                Size = slot.PartySize,
                Max = slot.PartyMax,
            },
        };

        slot.DetailsUrl = ProcessUrl(slot.DetailsUrl, FieldLimits.TextUrl);
        slot.StateUrl = ProcessUrl(slot.StateUrl, FieldLimits.TextUrl);

        try
        {
            rp.DetailsUrl = slot.DetailsUrl;
            rp.StateUrl = slot.StateUrl;
        }
        catch (Exception e)
        {
            result.ErrorMessage = e.Message;
            return result;
        }

        try
        {
            slot.SmallImageKey = NormalizeImageKey(slot.SmallImageKey, "Small", out string? smallField);
            if (smallField is not null)
            {
                result.ImageErrorField = smallField;
                throw new ArgumentException(smallField);
            }

            slot.LargeImageKey = NormalizeImageKey(slot.LargeImageKey, "Large", out string? largeField);
            if (largeField is not null)
            {
                result.ImageErrorField = largeField;
                throw new ArgumentException(largeField);
            }

            slot.LargeImageUrl = ProcessUrl(slot.LargeImageUrl, FieldLimits.TextUrl);
            slot.SmallImageUrl = ProcessUrl(slot.SmallImageUrl, FieldLimits.TextUrl);

            rp.Assets = new Assets
            {
                LargeImageKey = Proxify(slot.LargeImageKey),
                LargeImageText = slot.LargeImageText,
                LargeImageUrl = slot.LargeImageUrl,
                SmallImageKey = Proxify(slot.SmallImageKey),
                SmallImageText = slot.SmallImageText,
                SmallImageUrl = slot.SmallImageUrl,
            };
        }
        catch (Exception e)
        {
            if (e is ArgumentException)
                result.ImageErrorField = e.Message;
            else
                result.ErrorMessage = e.Message;
            return result;
        }

        slot.Button1Url = ProcessUrl(slot.Button1Url, FieldLimits.ButtonUrl);
        slot.Button2Url = ProcessUrl(slot.Button2Url, FieldLimits.ButtonUrl);

        try
        {
            if (!string.IsNullOrEmpty(slot.Button1Text) && !string.IsNullOrEmpty(slot.Button1Url))
                result.Buttons.Add(new DButton { Label = slot.Button1Text, Url = slot.Button1Url });

            if (!string.IsNullOrEmpty(slot.Button2Text) && !string.IsNullOrEmpty(slot.Button2Url))
                result.Buttons.Add(new DButton { Label = slot.Button2Text, Url = slot.Button2Url });
        }
        catch
        {
            result.ErrorMessage = PresenceBuildErrors.InvalidUrl;
            return result;
        }

        rp.Buttons = result.Buttons.ToArray();

        switch (slot.TimestampType)
        {
            case ActivityTimestampType.SinceLastConnection:
                rp.Timestamps = new Timestamps(context.TimestampConnectedUtc);
                break;
            case ActivityTimestampType.SinceStartup:
                rp.Timestamps = new Timestamps(context.TimestampStartedUtc);
                break;
            case ActivityTimestampType.SincePresenceUpdate:
                rp.Timestamps = new Timestamps(context.UtcNow);
                break;
            case ActivityTimestampType.LocalTime:
                rp.Timestamps = new Timestamps(context.UtcNow.Subtract(
                    new TimeSpan(context.LocalNow.Hour, context.LocalNow.Minute, context.LocalNow.Second)));
                result.NeedsLocalTimeTimer = true;
                break;
            case ActivityTimestampType.Custom:
                DateTime epoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                DateTime customStart = slot.CustomTimestamp.ToUniversalTime();
                DateTime customEnd = slot.CustomTimestampEnd.ToUniversalTime();
                // Discord timestamps are milliseconds since 1970, so earlier dates overflow.
                if (customStart < epoch || (slot.CustomTimestampEndEnabled && customEnd <= customStart))
                {
                    result.ErrorMessage = PresenceBuildErrors.InvalidTimestamp;
                    return result;
                }
                if (slot.CustomTimestampEndEnabled)
                    rp.Timestamps = new Timestamps(customStart, customEnd);
                else if (customStart.CompareTo(context.UtcNow) < 0)
                    rp.Timestamps = new Timestamps(customStart);
                else
                    rp.Timestamps = new Timestamps(context.UtcNow, customStart);
                break;
        }

        result.Success = true;
        result.Presence = rp;
        return result;
    }

    public static string NormalizeLeadingSpace(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return text ?? "";

        if (text.StartsWith(U00A0, StringComparison.Ordinal) && text.Length < 128)
            return U200B + text;
        if (text.StartsWith(U00A0 + U00A0, StringComparison.Ordinal))
            return U200B + text.Substring(1);

        return text;
    }

    /// <summary>Adds https:// when missing, applies IDN host, truncates to the field limit.</summary>
    public static string ProcessUrl(string? url, int maxLength)
    {
        if (string.IsNullOrEmpty(url))
            return url ?? "";

        if (!url.Contains("://", StringComparison.Ordinal))
            url = "https://" + url;

        try
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out Uri? tempUri))
                url = tempUri.AbsoluteUri.Replace(tempUri.Host, tempUri.IdnHost);
        }
        catch
        {
        }

        return url.Substring(0, Math.Min(maxLength, url.Length));
    }

    /// <summary>Rewrites Discord CDN image links to customrp.xyz/proxy/ (kept from the old app).</summary>
    /// <remarks>
    /// Catbox links are blocked by Discord's image proxy, so they go through wsrv.nl.
    /// The file name stays in the URL path so Discord sees the .gif extension and keeps
    /// the animation. The n=-1 parameter keeps animated GIFs animated. The 512x512
    /// contain resize makes small images large enough for Discord's large image slot.
    /// </remarks>
    public static string Proxify(string? key)
    {
        if (string.IsNullOrEmpty(key))
            return key ?? "";

        string proxied = DiscordCdnRegex().Replace(key, "//customrp.xyz/proxy/");

        if (Uri.TryCreate(proxied, UriKind.Absolute, out Uri? uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
            (uri.Host.Equals("catbox.moe", StringComparison.OrdinalIgnoreCase) ||
             uri.Host.EndsWith(".catbox.moe", StringComparison.OrdinalIgnoreCase)))
        {
            string fileName = Uri.UnescapeDataString(uri.Segments[^1]).Trim('/');
            if (string.IsNullOrEmpty(fileName))
                fileName = "image";
            return "https://images.weserv.nl/" + Uri.EscapeDataString(fileName) +
                   "?url=" + Uri.EscapeDataString(proxied) +
                   "&n=-1&w=512&h=512&fit=contain&bg=transparent";
        }

        return proxied;
    }

    /// <summary>Normalises image keys that are full URLs; flags URLs too long for the mp:external format.</summary>
    public static string NormalizeImageKey(string? key, string fieldName, out string? errorField)
    {
        errorField = null;
        if (string.IsNullOrEmpty(key))
            return key ?? "";

        if (!Uri.TryCreate(key, UriKind.Absolute, out Uri? tempUri))
            return key;

        if (IsMpExternalStringOverLimit(tempUri))
        {
            errorField = fieldName;
            return key;
        }

        return tempUri.AbsoluteUri.Replace(tempUri.Host, tempUri.IdnHost);
    }

    public static bool IsMpExternalStringOverLimit(Uri uri)
    {
        string host = uri.IdnHost == "media.discordapp.net" ? "cdn.discordapp.com" : uri.IdnHost;
        return $"mp:external/43 characters that probably represent an id/{Uri.EscapeDataString(uri.Query)}/{uri.Scheme}/{host}{uri.AbsolutePath}".Length > 256;
    }
}
