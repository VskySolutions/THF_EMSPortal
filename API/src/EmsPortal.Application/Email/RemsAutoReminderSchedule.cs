using System.Globalization;
using EmsPortal.Application.Abstractions.Persistence;
using EmsPortal.Domain.Enums;

namespace EmsPortal.Application.Email;

/// <summary>When a client who still owes their COP form is reminded, in calendar days of the tenant's own time zone.</summary>
public static class RemsAutoReminderSchedule
{
    public const int FirstDay = 3;
    public const int SecondDay = 5;
    /// <summary>The last day the second may still go out after an outage; later than that it is not sent at all.</summary>
    public const int LastDay = 7;

    private const int FromHour = 9;
    private const int ToHour = 18;
    // What the invitation email promises the client.
    private const int DueInBusinessDays = 5;

    /// <summary>The reminder to send at this moment, or null.</summary>
    public static RemsAutoReminder? DueNow(RemsAutoReminderCandidate request, DateTime nowUtc)
    {
        var zone = Zone(request.TimeZoneId);
        var now = Local(nowUtc, zone);
        if (now.Hour < FromHour || now.Hour >= ToHour || request.SecondHandledOnUtc is not null)
        {
            return null;
        }

        var sent = Local(request.InviteSentOnUtc, zone).Date;
        var day = (now.Date - sent).Days;
        var (reminder, dueDay) = day switch
        {
            >= SecondDay and <= LastDay => ((RemsAutoReminder?)RemsAutoReminder.Second, SecondDay),
            >= FirstDay and < SecondDay when request.FirstHandledOnUtc is null => (RemsAutoReminder.First, FirstDay),
            _ => (null, 0),
        };
        if (reminder is null)
        {
            return null;
        }

        // Somebody reminded the client by hand on the due day or the day before: this one is skipped, not postponed.
        var manual = request.LastManualReminderOnUtc is { } at ? (Local(at, zone).Date - sent).Days : (int?)null;
        return manual >= dueDay - 1 ? null : reminder;
    }

    /// <summary>The day the invitation asked for the form by: five business days after it went out.</summary>
    public static string DueDate(RemsAutoReminderCandidate request)
    {
        var date = Local(request.InviteSentOnUtc, Zone(request.TimeZoneId)).Date;
        for (var left = DueInBusinessDays; left > 0;)
        {
            date = date.AddDays(1);
            if (date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                left--;
            }
        }
        return date.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture);
    }

    private static DateTime Local(DateTime utc, TimeZoneInfo zone)
        => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);

    private static TimeZoneInfo Zone(string id)
        => TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Utc;
}
