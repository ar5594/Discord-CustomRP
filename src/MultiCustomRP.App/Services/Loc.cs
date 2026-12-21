using System.Globalization;
using System.Windows;
using MultiCustomRP.Core.Validation;

namespace MultiCustomRP.App.Services;

/// <summary>Looks up localized UI strings from the swapped ResourceDictionary.</summary>
public static class Loc
{
    public static string Get(string key, string? fallback = null)
    {
        if (Application.Current?.TryFindResource(key) is string text && text.Length > 0)
            return text;

        return fallback ?? key;
    }

    public static string ForIssue(ValidationIssue issue) => Get("Validation." + issue.Code, issue.Message);

    public static string Format(string key, string fallback, params object?[] args)
    {
        string format = Get(key, fallback);
        try
        {
            return string.Format(CultureInfo.InvariantCulture, format, args);
        }
        catch (FormatException)
        {
            return format;
        }
    }
}
