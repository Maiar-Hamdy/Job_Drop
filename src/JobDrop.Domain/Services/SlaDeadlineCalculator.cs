using System;
using System.Collections.Generic;
using System.Text.Json;
using JobDrop.Domain.Entities.Companies;

namespace JobDrop.Domain.Services;

/// <summary>
/// Calculates 48h SLA deadlines.
/// Per spec: "48 ELAPSED HOURS excluding ENTIRE company non-working days/holidays"
/// Timer begins at DeliveredAtUtc (not OpenedAtUtc).
/// </summary>
public sealed class SlaDeadlineCalculator
{
    private const int SlaHours = 48;

    /// <summary>
    /// Calculates SLA due date from delivery time.
    /// If calendar is provided, skips non-working days and holidays.
    /// Otherwise uses strict 48h elapsed UTC.
    /// </summary>
    public DateTime CalculateDueAtUtc(
        DateTime deliveredAtUtc,
        CompanyCalendar? calendar,
        IReadOnlyCollection<CompanyHoliday>? holidays)
    {
        if (calendar is null || string.IsNullOrWhiteSpace(calendar.TimeZoneId))
        {
            // Strict 48h elapsed UTC fallback
            return deliveredAtUtc.AddHours(SlaHours);
        }

        // Parse working days once
        var workingDays = ParseWorkingDays(calendar.WorkingDaysJson);

        // Validate timezone explicitly (fail loudly per standards, no silent swallowing)
        TimeZoneInfo tz;
        try
        {
            tz = TimeZoneInfo.FindSystemTimeZoneById(calendar.TimeZoneId);
        }
        catch (TimeZoneNotFoundException ex)
        {
            throw new InvalidOperationException($"Invalid TimeZoneId '{calendar.TimeZoneId}' configured for company.", ex);
        }

        var current = deliveredAtUtc;
        var remainingHours = SlaHours;
        var safetyCounter = 0;
        const int maxIterations = 10000; // Prevent infinite loop

        while (remainingHours > 0 && safetyCounter < maxIterations)
        {
            current = current.AddHours(1);
            safetyCounter++;

            if (IsNonWorkingTime(current, tz, workingDays, holidays))
            {
                continue;
            }

            remainingHours--;
        }

        return current;
    }

    /// <summary>
    /// Determines if SLA has expired.
    /// </summary>
    public bool IsExpired(DateTime dueAtUtc, DateTime nowUtc)
    {
        return nowUtc >= dueAtUtc;
    }

    /// <summary>
    /// Calculates remaining seconds for live countdown.
    /// </summary>
    public int GetRemainingSeconds(DateTime dueAtUtc, DateTime nowUtc)
    {
        var remaining = (dueAtUtc - nowUtc).TotalSeconds;
        return remaining > 0 ? (int)remaining : 0;
    }

    private static bool IsNonWorkingTime(
        DateTime utcTime,
        TimeZoneInfo tz,
        IReadOnlyCollection<int> workingDays,
        IReadOnlyCollection<CompanyHoliday>? holidays)
    {
        var localTime = TimeZoneInfo.ConvertTimeFromUtc(utcTime, tz);
        var localDayOfWeek = (int)localTime.DayOfWeek; // 0 = Sunday, 6 = Saturday

        // Check working days
        if (workingDays.Count > 0 && !workingDays.Contains(localDayOfWeek))
        {
            return true;
        }

        // Check holidays
        if (holidays != null && holidays.Count > 0)
        {
            var localDate = localTime.Date;
            foreach (var holiday in holidays)
            {
                if (holiday.HolidayDate == DateOnly.FromDateTime(localDate))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static IReadOnlyCollection<int> ParseWorkingDays(string workingDaysJson)
    {
        if (string.IsNullOrWhiteSpace(workingDaysJson))
        {
            return new List<int> { 1, 2, 3, 4, 5 }; // Default to Mon-Fri
        }

        try
        {
            var days = JsonSerializer.Deserialize<List<int>>(workingDaysJson);
            return days ?? new List<int> { 1, 2, 3, 4, 5 };
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Invalid WorkingDaysJson format: '{workingDaysJson}'.", ex);
        }
    }
}

