namespace MigraineDiary.Api.Services;

/// <summary>
/// Validates a vital measurement against a migraine attack's calendar or exact-time period.
/// </summary>
internal static class MigraineAttackPeriodValidator
{
    public static bool IsWithinPeriod(
        DateTimeOffset measuredAt,
        DateOnly startDate,
        DateOnly endDate,
        DateTimeOffset? startAt,
        DateTimeOffset? endAt)
    {
        var normalizedMeasuredAt = measuredAt.ToUniversalTime();
        var normalizedStartAt = startAt?.ToUniversalTime();
        var normalizedEndAt = endAt?.ToUniversalTime();

        // When both exact boundaries are known, compare instants.
        if (normalizedStartAt.HasValue && normalizedEndAt.HasValue)
        {
            return normalizedMeasuredAt >= normalizedStartAt.Value &&
                   normalizedMeasuredAt <= normalizedEndAt.Value;
        }

        // If at least one exact boundary is unknown, also enforce the calendar range.
        // The current model stores no original measurement timezone, so legacy/date-only
        // validation uses the UTC calendar date.
        var measuredDate = DateOnly.FromDateTime(normalizedMeasuredAt.UtcDateTime);

        if (measuredDate < startDate || measuredDate > endDate)
        {
            return false;
        }

        if (normalizedStartAt.HasValue &&
            normalizedMeasuredAt < normalizedStartAt.Value)
        {
            return false;
        }

        if (normalizedEndAt.HasValue &&
            normalizedMeasuredAt > normalizedEndAt.Value)
        {
            return false;
        }

        return true;
    }
}
