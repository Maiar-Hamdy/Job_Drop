using System;
using System.Collections.Generic;
using JobDrop.Domain.Common;
using JobDrop.Domain.Entities.Companies;

namespace JobDrop.Domain.Services;

/// <summary>
/// Calculates SLA deadlines and provides SLA status checks.
/// Per BE-01: DueAtUtc = DeliveredAtUtc + 48 elapsed hours.
/// Queued applications do not consume the response window (deliveredAtUtc is null).
/// </summary>
public sealed class SlaDeadlineCalculator
{
    private const int DefaultSlaHours = 48;

    /// <summary>
    /// Calculates SLA due date from delivery time.
    /// Uses IDateTimeProvider for testability without violating Clean Architecture.
    /// </summary>
    public DateTimeOffset CalculateDueAtUtc(
        DateTimeOffset deliveredAtUtc,
        IDateTimeProvider dateTimeProvider,
        CompanyCalendar? calendar = null,
        IReadOnlyCollection<CompanyHoliday>? holidays = null)
    {
        // BE-01 Baseline: Strict 48h elapsed UTC.
        // Future policy versions (D-01) can expand this to skip non-working hours 
        // using the calendar/holidays parameters without changing the method signature.
        return deliveredAtUtc.AddHours(DefaultSlaHours);
    }

    /// <summary>
    /// Checks if an SLA has expired based on the current time.
    /// </summary>
    public bool IsExpired(DateTimeOffset dueAtUtc, IDateTimeProvider dateTimeProvider)
    {
        return dateTimeProvider.UtcNow >= dueAtUtc;
    }

    /// <summary>
    /// Gets the remaining seconds until SLA expiration.
    /// Returns 0 if already expired.
    /// </summary>
    public long GetRemainingSeconds(DateTimeOffset dueAtUtc, IDateTimeProvider dateTimeProvider)
    {
        var remaining = dueAtUtc - dateTimeProvider.UtcNow;
        return remaining.TotalSeconds > 0 ? (long)remaining.TotalSeconds : 0;
    }
}
