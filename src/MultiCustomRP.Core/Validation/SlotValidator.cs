using System.Text;
using MultiCustomRP.Core.Models;

namespace MultiCustomRP.Core.Validation;

/// <summary>
/// Field rules from the old editor: character limits, UTF-8 byte limit for button
/// labels, no single-character values, and non-negative party numbers.
/// </summary>
public static class SlotValidator
{
    public static IReadOnlyList<ValidationIssue> Validate(ActivitySlot slot, bool connectRequirements = false)
    {
        ArgumentNullException.ThrowIfNull(slot);

        var issues = new List<ValidationIssue>();

        string appId = (slot.ApplicationId ?? "").Trim();
        if (appId.Length > FieldLimits.ApplicationId)
            issues.Add(new(nameof(slot.ApplicationId), ValidationCodes.TooLong,
                $"Application ID must be at most {FieldLimits.ApplicationId} characters."));
        if (connectRequirements && appId.Length == 0)
            issues.Add(new(nameof(slot.ApplicationId), ValidationCodes.Required,
                "Enter an Application ID before connecting."));

        CheckText(issues, nameof(slot.Name), slot.Name, FieldLimits.Name);
        CheckText(issues, nameof(slot.Details), slot.Details, FieldLimits.Details);
        CheckText(issues, nameof(slot.State), slot.State, FieldLimits.State);
        CheckText(issues, nameof(slot.LargeImageText), slot.LargeImageText, FieldLimits.ImageText);
        CheckText(issues, nameof(slot.SmallImageText), slot.SmallImageText, FieldLimits.ImageText);
        CheckText(issues, nameof(slot.DetailsUrl), slot.DetailsUrl, FieldLimits.TextUrl);
        CheckText(issues, nameof(slot.StateUrl), slot.StateUrl, FieldLimits.TextUrl);
        CheckText(issues, nameof(slot.LargeImageUrl), slot.LargeImageUrl, FieldLimits.TextUrl);
        CheckText(issues, nameof(slot.SmallImageUrl), slot.SmallImageUrl, FieldLimits.TextUrl);
        CheckText(issues, nameof(slot.Button1Url), slot.Button1Url, FieldLimits.ButtonUrl);
        CheckText(issues, nameof(slot.Button2Url), slot.Button2Url, FieldLimits.ButtonUrl);

        CheckButtonText(issues, nameof(slot.Button1Text), slot.Button1Text);
        CheckButtonText(issues, nameof(slot.Button2Text), slot.Button2Text);

        CheckButtonPair(issues, "1", slot.Button1Text, slot.Button1Url);
        CheckButtonPair(issues, "2", slot.Button2Text, slot.Button2Url);

        if (slot.PartySize < 0)
            issues.Add(new(nameof(slot.PartySize), ValidationCodes.NegativeNumber, "Party size cannot be negative."));
        if (slot.PartyMax < 0)
            issues.Add(new(nameof(slot.PartyMax), ValidationCodes.NegativeNumber, "Party maximum cannot be negative."));

        if (slot.TimestampType == ActivityTimestampType.Custom)
        {
            DateTime epoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            DateTime startUtc = slot.CustomTimestamp.ToUniversalTime();
            if (startUtc < epoch)
                issues.Add(new(nameof(slot.CustomTimestamp), ValidationCodes.InvalidTimestamp,
                    "Choose a start date. Dates before 1970 are not supported."));

            if (slot.CustomTimestampEndEnabled)
            {
                DateTime endUtc = slot.CustomTimestampEnd.ToUniversalTime();
                if (endUtc < epoch || endUtc <= startUtc)
                    issues.Add(new(nameof(slot.CustomTimestampEnd), ValidationCodes.InvalidTimestampEnd,
                        "End date must be after the start date."));
            }
        }

        if (connectRequirements && slot.Type < 0)
            issues.Add(new(nameof(slot.Type), ValidationCodes.TypeRequired,
                "Choose an activity type before connecting."));

        // Discord shows nothing for a completely blank activity, so do not let it connect silently.
        if (connectRequirements && IsEmptyActivity(slot))
            issues.Add(new(nameof(slot.Name), ValidationCodes.EmptyActivity,
                "Add a name, text, or an image before connecting."));

        return issues;
    }

    private static bool IsEmptyActivity(ActivitySlot slot) =>
        string.IsNullOrWhiteSpace(slot.Name)
        && string.IsNullOrWhiteSpace(slot.Details)
        && string.IsNullOrWhiteSpace(slot.State)
        && string.IsNullOrWhiteSpace(slot.LargeImageKey)
        && string.IsNullOrWhiteSpace(slot.SmallImageKey)
        && string.IsNullOrWhiteSpace(slot.Button1Text)
        && string.IsNullOrWhiteSpace(slot.Button2Text);

    public static bool IsValid(ActivitySlot slot, bool connectRequirements = false) =>
        Validate(slot, connectRequirements).All(i => !i.IsError);

    /// <summary>
    /// Applies the editor clean-up rules that must happen before saving or building:
    /// trim the application ID and URLs/image keys, fix party numbers like the old UI.
    /// </summary>
    public static void ApplyLegacyFixes(ActivitySlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);

        slot.ApplicationId = (slot.ApplicationId ?? "").Trim();

        if (slot.PartySize < 0)
            slot.PartySize = 0;
        if (slot.PartyMax < 0)
            slot.PartyMax = 0;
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
    }

    private static void CheckText(List<ValidationIssue> issues, string field, string? value, int maxLength)
    {
        string text = (value ?? "").Trim();
        if (text.Length == 0)
            return;

        if (text.Length == 1)
            issues.Add(new(field, ValidationCodes.SingleCharacter, "A single character is not allowed."));
        else if (text.Length > maxLength)
            issues.Add(new(field, ValidationCodes.TooLong, $"Maximum length is {maxLength} characters."));
    }

    private static void CheckButtonText(List<ValidationIssue> issues, string field, string? value)
    {
        string text = (value ?? "").Trim();
        if (text.Length == 0)
            return;

        if (text.Length == 1)
        {
            issues.Add(new(field, ValidationCodes.SingleCharacter, "A single character is not allowed."));
            return;
        }

        if (Encoding.UTF8.GetByteCount(text) > FieldLimits.ButtonTextBytes)
            issues.Add(new(field, ValidationCodes.TooLongBytes,
                $"Button text must be at most {FieldLimits.ButtonTextBytes} bytes (UTF-8)."));
    }

    private static void CheckButtonPair(List<ValidationIssue> issues, string index, string? text, string? url)
    {
        string label = (text ?? "").Trim();
        string link = (url ?? "").Trim();

        if (label.Length > 0 && link.Length == 0)
            issues.Add(new($"Button{index}Url", ValidationCodes.ButtonMissingUrl,
                "Add a URL for the button, or clear its text.", ValidationSeverity.Warning));
        else if (label.Length == 0 && link.Length > 0)
            issues.Add(new($"Button{index}Text", ValidationCodes.ButtonMissingText,
                "Add button text, or clear its URL.", ValidationSeverity.Warning));
    }
}
