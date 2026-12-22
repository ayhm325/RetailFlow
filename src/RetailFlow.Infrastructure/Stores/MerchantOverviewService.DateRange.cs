using RetailFlow.Application.Stores;

namespace RetailFlow.Infrastructure.Stores;

public sealed partial class MerchantOverviewService
{
    private static string ResolveSqlServerTimeZoneId(TimeZoneInfo timeZone)
    {
        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZone.Id, out var windowsId)
            && !string.IsNullOrWhiteSpace(windowsId))
        {
            return windowsId;
        }

        return timeZone.Id;
    }

    internal static ResolvedDateRange ResolveDateRange(
        MerchantOverviewQuery query,
        DateOnly todayLocal,
        TimeZoneInfo timeZone)
    {
        var preset = (query.Preset ?? "last30").Trim().ToLowerInvariant();
        DateOnly fromDate;
        DateOnly toDate;

        switch (preset)
        {
            case "today":
                fromDate = todayLocal;
                toDate = todayLocal;
                break;
            case "yesterday":
                fromDate = todayLocal.AddDays(-1);
                toDate = todayLocal.AddDays(-1);
                break;
            case "last7":
                fromDate = todayLocal.AddDays(-6);
                toDate = todayLocal;
                break;
            case "last90":
                fromDate = todayLocal.AddDays(-89);
                toDate = todayLocal;
                break;
            case "custom":
                fromDate = query.FromDate ?? todayLocal.AddDays(-29);
                toDate = query.ToDate ?? todayLocal;
                if (fromDate > toDate)
                {
                    (fromDate, toDate) = (toDate, fromDate);
                }
                break;
            default:
                preset = "last30";
                fromDate = todayLocal.AddDays(-29);
                toDate = todayLocal;
                break;
        }

        int totalDays = toDate.DayNumber - fromDate.DayNumber + 1;
        if (totalDays > 1095)
        {
            fromDate = toDate.AddDays(-1094);
            totalDays = 1095;
        }

        var prevToDate = fromDate.AddDays(-1);
        var prevFromDate = prevToDate.AddDays(-(totalDays - 1));

        string chartInterval = totalDays <= 90
            ? "daily"
            : totalDays <= 365
                ? "weekly"
                : "monthly";

        return new ResolvedDateRange(
            preset,
            fromDate,
            toDate,
            totalDays,
            ToUtcStartOfDay(fromDate, timeZone),
            ToUtcStartOfDay(toDate.AddDays(1), timeZone),
            prevFromDate,
            prevToDate,
            ToUtcStartOfDay(prevFromDate, timeZone),
            chartInterval);
    }

    private static List<DateOnly> BuildIntervalBuckets(DateOnly fromDate, DateOnly toDate, string chartInterval)
    {
        var buckets = new List<DateOnly>();
        if (chartInterval == "monthly")
        {
            var cursor = new DateOnly(fromDate.Year, fromDate.Month, 1);
            var endMonth = new DateOnly(toDate.Year, toDate.Month, 1);
            while (cursor <= endMonth)
            {
                buckets.Add(cursor);
                cursor = cursor.AddMonths(1);
            }
            return buckets;
        }

        if (chartInterval == "weekly")
        {
            var cursor = fromDate;
            while (cursor <= toDate)
            {
                buckets.Add(cursor);
                cursor = cursor.AddDays(7);
            }
            return buckets;
        }

        for (var d = fromDate; d <= toDate; d = d.AddDays(1))
        {
            buckets.Add(d);
        }
        return buckets;
    }

    private static DateOnly GetBucketKey(DateOnly localDate, DateOnly periodStart, string chartInterval)
    {
        if (chartInterval == "monthly")
        {
            return new DateOnly(localDate.Year, localDate.Month, 1);
        }

        if (chartInterval == "weekly")
        {
            var weekIndex = (localDate.DayNumber - periodStart.DayNumber) / 7;
            return periodStart.AddDays(weekIndex * 7);
        }

        return localDate;
    }

    internal static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return TimeZoneInfo.Utc;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    internal static DateTimeOffset ToUtcStartOfDay(DateOnly date, TimeZoneInfo timeZone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue);
        if (timeZone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        TimeSpan offset;
        if (timeZone.IsAmbiguousTime(local))
        {
            var offsets = timeZone.GetAmbiguousTimeOffsets(local);
            offset = offsets.Max(); // Earlier UTC instant for deterministic boundary
        }
        else
        {
            offset = timeZone.GetUtcOffset(local);
        }

        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    internal sealed record ResolvedDateRange(
        string Preset,
        DateOnly FromDate,
        DateOnly ToDate,
        int TotalDays,
        DateTimeOffset StartUtc,
        DateTimeOffset EndUtcExclusive,
        DateOnly PreviousFromDate,
        DateOnly PreviousToDate,
        DateTimeOffset PreviousStartUtc,
        string ChartInterval);
}
