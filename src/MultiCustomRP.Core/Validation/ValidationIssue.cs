namespace MultiCustomRP.Core.Validation;

public enum ValidationSeverity
{
    Warning,
    Error,
}

/// <summary>
/// One validation problem. <see cref="Code"/> is stable and can be localized by the UI;
/// <see cref="Message"/> is a readable English fallback.
/// </summary>
public sealed record ValidationIssue(
    string Field,
    string Code,
    string Message,
    ValidationSeverity Severity = ValidationSeverity.Error)
{
    public bool IsError => Severity == ValidationSeverity.Error;
}

public static class ValidationCodes
{
    public const string Required = "required";
    public const string TooLong = "too_long";
    public const string TooLongBytes = "too_long_bytes";
    public const string SingleCharacter = "single_character";
    public const string NegativeNumber = "negative_number";
    public const string DuplicateApplicationId = "duplicate_application_id";
    public const string DuplicateName = "duplicate_name";
    public const string MultiplePlaying = "multiple_playing";
    public const string MaxEnabled = "max_enabled";
    public const string DisabledSlot = "disabled_slot";
    public const string ButtonMissingUrl = "button_missing_url";
    public const string ButtonMissingText = "button_missing_text";
    public const string NoSlots = "no_slots";
    public const string EmptyActivity = "empty_activity";
    public const string TypeRequired = "type_required";
    public const string InvalidTimestamp = "invalid_timestamp";
    public const string InvalidTimestampEnd = "invalid_timestamp_end";
    public const string InvalidDate = "invalid_date";
}

/// <summary>Field length limits from the old editor and the Discord API.</summary>
public static class FieldLimits
{
    public const int ApplicationId = 19;
    public const int Name = 256;
    public const int Details = 128;
    public const int State = 128;
    public const int ImageText = 128;
    public const int TextUrl = 256;
    public const int ButtonTextBytes = 31;
    public const int ButtonUrl = 512;

    public const int MaxEnabledActivities = 5;

    public const int MatchListOrderDelayMinSeconds = 1;
    public const int MatchListOrderDelayMaxSeconds = 300;

    public const decimal CycleIntervalMaxMinutes = 1440;
    public const decimal CycleIntervalMaxSeconds = 59;
}
