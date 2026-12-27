using MultiCustomRP.Core.Models;
using DiscordRPC;

namespace MultiCustomRP.Core.Validation;

/// <summary>
/// Activity chart rules (same as the old app):
/// - at most 5 enabled activities (Multi-RP mode),
/// - enabled activities must not share an Application ID (Multi-RP mode),
/// - only one enabled Playing activity (Discord shows one Playing card per account).
/// </summary>
public static class ActivityChartValidator
{
    public static string NormalizeApplicationId(string? applicationId) =>
        string.IsNullOrWhiteSpace(applicationId) ? "" : applicationId.Trim();

    public static string NormalizeName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? "" : name.Trim();

    public static IReadOnlyList<ValidationIssue> ValidateChart(IReadOnlyList<ActivitySlot> slots, RpcMode mode)
    {
        ArgumentNullException.ThrowIfNull(slots);

        var issues = new List<ValidationIssue>();
        var enabled = slots.Where(s => s is not null && s.Enabled).ToList();

        if (mode == RpcMode.Multi && enabled.Count > FieldLimits.MaxEnabledActivities)
            issues.Add(new("Slots", ValidationCodes.MaxEnabled,
                $"Discord shows at most {FieldLimits.MaxEnabledActivities} enabled activities."));

        if (mode == RpcMode.Multi)
        {
            foreach (var group in enabled
                         .Select(s => NormalizeApplicationId(s.ApplicationId))
                         .Where(id => id.Length > 0)
                         .GroupBy(id => id, StringComparer.OrdinalIgnoreCase)
                         .Where(g => g.Count() > 1))
            {
                issues.Add(new("Slots", ValidationCodes.DuplicateApplicationId,
                    $"Enabled activities share Application ID {group.Key}. Each one needs its own ID."));
            }
        }

        int playingCount = enabled.Count(s => s.ActivityType == ActivityType.Playing);
        if (playingCount > 1)
            issues.Add(new("Slots", ValidationCodes.MultiplePlaying,
                "Only one enabled Playing activity can appear on Discord. Disable or change the others."));

        // Discord merges activities with the same name into one card. Warn, do not block.
        foreach (var group in enabled
                     .Select(s => NormalizeName(s.Name))
                     .Where(n => n.Length > 0)
                     .GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
                     .Where(g => g.Count() > 1))
        {
            issues.Add(new("Slots", ValidationCodes.DuplicateName,
                $"Enabled activities share the name {group.Key}. Discord shows only one card for them.",
                ValidationSeverity.Warning));
        }

        return issues;
    }

    /// <summary>Mirrors the old Connect All check.</summary>
    public static IReadOnlyList<ValidationIssue> ValidateForConnectAll(IReadOnlyList<ActivitySlot> slots, RpcMode mode)
    {
        return ValidateChart(slots, mode);
    }

    /// <summary>Mirrors the old per-slot Connect check.</summary>
    public static IReadOnlyList<ValidationIssue> ValidateSlotForConnect(ActivitySlot? slot, IReadOnlyList<ActivitySlot> slots, RpcMode mode)
    {
        ArgumentNullException.ThrowIfNull(slots);

        var issues = new List<ValidationIssue>();
        if (slot is null)
        {
            issues.Add(new("Slot", ValidationCodes.NoSlots, "No activity selected."));
            return issues;
        }

        if (!slot.Enabled && mode == RpcMode.Multi)
            issues.Add(new(nameof(slot.Enabled), ValidationCodes.DisabledSlot,
                "This activity is disabled. Enable it before connecting."));

        string appId = NormalizeApplicationId(slot.ApplicationId);
        if (appId.Length == 0)
            issues.Add(new(nameof(slot.ApplicationId), ValidationCodes.Required,
                "Enter an Application ID before connecting."));

        if (mode == RpcMode.Multi && appId.Length > 0 &&
            slots.Any(s => s.SlotId != slot.SlotId && s.Enabled &&
                           NormalizeApplicationId(s.ApplicationId).Equals(appId, StringComparison.OrdinalIgnoreCase)))
        {
            issues.Add(new(nameof(slot.ApplicationId), ValidationCodes.DuplicateApplicationId,
                "This Application ID is already used by another enabled activity."));
        }

        if (slot.ActivityType == ActivityType.Playing)
        {
            bool otherPlaying = slots.Any(s =>
                s.SlotId != slot.SlotId &&
                s.ActivityType == ActivityType.Playing &&
                (mode == RpcMode.Multi ? s.Enabled : true));

            if (otherPlaying)
                issues.Add(new(nameof(slot.Type), ValidationCodes.MultiplePlaying,
                    "Only one enabled Playing activity can appear on Discord at a time."));
        }

        string name = NormalizeName(slot.Name);
        if (name.Length > 0 && slots.Any(s => s.SlotId != slot.SlotId && s.Enabled &&
                NormalizeName(s.Name).Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            issues.Add(new(nameof(slot.Name), ValidationCodes.DuplicateName,
                "Another enabled activity uses this name. Discord shows only one card for them.",
                ValidationSeverity.Warning));
        }

        return issues;
    }

    /// <summary>Mirrors the old "can enable this slot" check.</summary>
    public static IReadOnlyList<ValidationIssue> CanEnable(ActivitySlot slot, IReadOnlyList<ActivitySlot> slots, RpcMode mode)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(slots);

        var issues = new List<ValidationIssue>();
        if (mode != RpcMode.Multi)
            return issues;

        int enabledOthers = slots.Count(s => s.Enabled && s.SlotId != slot.SlotId);
        if (enabledOthers >= FieldLimits.MaxEnabledActivities)
            issues.Add(new("Slots", ValidationCodes.MaxEnabled,
                $"Discord only shows up to {FieldLimits.MaxEnabledActivities} enabled activities. Disable another one first."));

        string appId = NormalizeApplicationId(slot.ApplicationId);
        if (appId.Length > 0 &&
            slots.Any(s => s.Enabled && s.SlotId != slot.SlotId &&
                           NormalizeApplicationId(s.ApplicationId).Equals(appId, StringComparison.OrdinalIgnoreCase)))
        {
            issues.Add(new(nameof(slot.ApplicationId), ValidationCodes.DuplicateApplicationId,
                "Another enabled activity already uses this Application ID."));
        }

        if (slot.ActivityType == ActivityType.Playing &&
            slots.Any(s => s.Enabled && s.SlotId != slot.SlotId && s.ActivityType == ActivityType.Playing))
        {
            issues.Add(new(nameof(slot.Type), ValidationCodes.MultiplePlaying,
                "Only one Playing activity can be enabled at a time."));
        }

        string name = NormalizeName(slot.Name);
        if (name.Length > 0 &&
            slots.Any(s => s.Enabled && s.SlotId != slot.SlotId &&
                           NormalizeName(s.Name).Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            issues.Add(new(nameof(slot.Name), ValidationCodes.DuplicateName,
                "Another enabled activity uses this name. Discord shows only one card for them.",
                ValidationSeverity.Warning));
        }

        return issues;
    }

    /// <summary>
    /// Keeps chart order when switching to Multi-RP mode: the first allowed enabled
    /// slots stay on; the rest turn off (same rule as the old EnforceEnabledSlotCapForMultiMode).
    /// </summary>
    public static void EnforceEnabledCapForMulti(IList<ActivitySlot> slots)
    {
        ArgumentNullException.ThrowIfNull(slots);

        int enabledCount = 0;
        bool playingKept = false;
        var keptAppIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var slot in slots)
        {
            if (!slot.Enabled)
                continue;

            string appId = NormalizeApplicationId(slot.ApplicationId);
            bool appClash = appId.Length > 0 && keptAppIds.Contains(appId);
            bool playingClash = slot.ActivityType == ActivityType.Playing && playingKept;

            if (enabledCount >= FieldLimits.MaxEnabledActivities || appClash || playingClash)
            {
                slot.Enabled = false;
                continue;
            }

            enabledCount++;
            if (slot.ActivityType == ActivityType.Playing)
                playingKept = true;
            if (appId.Length > 0)
                keptAppIds.Add(appId);
        }
    }
}
