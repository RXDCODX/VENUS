using Quartz;

namespace Venera.Application.Services;

public static class CronHelper
{
    public static bool IsValid(string expression)
    {
        if (string.IsNullOrWhiteSpace(expression)) return false;
        return CronExpression.IsValidExpression(expression);
    }

    public static IReadOnlyList<DateTimeOffset> GetNextOccurrences(string expression, string timeZoneId, int count = 5)
    {
        if (!IsValid(expression)) return [];
        try
        {
            var cron = new CronExpression(expression);
            TimeZoneInfo tz;
            try { tz = TimeZoneConverter.TZConvert.GetTimeZoneInfo(timeZoneId); }
            catch { tz = TimeZoneInfo.Utc; }
            cron.TimeZone = tz;
            var results = new List<DateTimeOffset>(count);
            var now = DateTimeOffset.UtcNow;
            var next = cron.GetNextValidTimeAfter(now);
            while (next.HasValue && results.Count < count)
            {
                results.Add(next.Value);
                next = cron.GetNextValidTimeAfter(next.Value);
            }
            return results;
        }
        catch
        {
            return [];
        }
    }
}
