using System.Globalization;
using System.Text.RegularExpressions;

namespace Reminders.Windows.Services;

// Only interpret a complete suffix. The user can keep the literal text instead.
internal sealed record QuickSchedule(string Title, DateTime Day, TimeSpan? Time)
{
    private static readonly Regex Suffix = new(
        @"\s+(?<day>today|tomorrow|monday|tuesday|wednesday|thursday|friday|saturday|sunday|\d{4}-\d{2}-\d{2})(?:\s+(?:at\s+)?(?<h>\d{1,2})(?::(?<m>\d{2}))?\s*(?<ampm>am|pm)?)?$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    public static QuickSchedule? Parse(string input, DateTime today)
    {
        input = input.Trim();
        var match = Suffix.Match(input);
        if (!match.Success || match.Index == 0) return null;
        var day = match.Groups["day"].Value.ToLowerInvariant();
        var date = today.Date;
        if (day == "tomorrow") date = date.AddDays(1);
        else if (Enum.TryParse<DayOfWeek>(day, true, out var weekday))
            date = date.AddDays(((int)weekday - (int)date.DayOfWeek + 6) % 7 + 1);
        else if (day != "today" && (!DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out date) || date.Year is < 1900 or > 2100)) return null;
        TimeSpan? time = null;
        if (match.Groups["h"].Success)
        {
            if (!int.TryParse(match.Groups["h"].Value, out var hour) || hour > 23) return null;
            var minute = 0;
            if (match.Groups["m"].Success && (!int.TryParse(match.Groups["m"].Value, out minute) || minute > 59)) return null;
            var period = match.Groups["ampm"].Value.ToLowerInvariant();
            if (period.Length > 0)
            {
                if (hour is < 1 or > 12) return null;
                hour = hour % 12 + (period == "pm" ? 12 : 0);
            }
            time = new(hour, minute, 0);
        }
        return new(input[..match.Index].TrimEnd(), date, time);
    }

    public string Preview => Time is { } time ? Day.Add(time).ToString("f") : Day.ToString("D");
}
