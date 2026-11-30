using System.Globalization;
using ItsTimeToPray.Core.Hijri;

namespace ItsTimeToPray.Core.Occasions;

/// <summary>
/// A remaining time split into non-overlapping calendar units —
/// months, weeks, days, hours, minutes, seconds — so a countdown reads as
/// "1 month, 2 weeks, 3 days, 4 hours…" in either language.
/// </summary>
public sealed record CountdownBreakdown(int Months, int Weeks, int Days, int Hours, int Minutes, int Seconds)
{
    /// <summary>
    /// Splits <paramref name="target"/> − <paramref name="now"/>. With
    /// <paramref name="hijriMonths"/> the month unit follows the Hijri
    /// calendar (shifted by <paramref name="hijriAdjustment"/> days), so a
    /// "months left of the Hijri year" countdown matches the date line.
    /// </summary>
    public static CountdownBreakdown From(
        DateTime now,
        DateTime target,
        bool hijriMonths = false,
        int hijriAdjustment = 0)
    {
        if (target <= now)
            return new CountdownBreakdown(0, 0, 0, 0, 0, 0);

        var months = FullMonths(now, target, hijriMonths, hijriAdjustment);
        var afterMonths = AddMonths(now, months, hijriMonths, hijriAdjustment);

        // The month arithmetic above can overshoot by a few hours (target
        // at midnight, now with a time-of-day): step back one month.
        if (afterMonths > target && months > 0)
        {
            months--;
            afterMonths = AddMonths(now, months, hijriMonths, hijriAdjustment);
        }

        var rest = target - afterMonths;
        if (rest < TimeSpan.Zero)
            rest = TimeSpan.Zero;

        var wholeDays = (int)rest.TotalDays;
        return new CountdownBreakdown(
            months,
            wholeDays / 7,
            wholeDays % 7,
            rest.Hours,
            rest.Minutes,
            rest.Seconds);
    }

    /// <summary>
    /// Localized "3 days" / "3 أيام" phrase for use after "بعد" / "in":
    /// the dual takes the accusative there — "بعد يومين", never the
    /// nominative "بعد يومان".
    /// </summary>
    public static string FormatDays(int days, string language)
    {
        if (language == "ar" && Math.Abs(days) == 2)
            return "يومين";

        return Unit("Day", days, language);
    }

    /// <summary>Joins the non-zero units: "شهر و11 يومًا و3 ساعات…".</summary>
    public string Format(string language)
    {
        var parts = new List<string>();
        if (Months > 0) parts.Add(Unit("Month", Months, language));
        if (Weeks > 0) parts.Add(Unit("Week", Weeks, language));
        if (Days > 0) parts.Add(Unit("Day", Days, language));
        if (Hours > 0) parts.Add(Unit("Hour", Hours, language));
        if (Minutes > 0) parts.Add(Unit("Minute", Minutes, language));
        if (Seconds > 0 || parts.Count == 0) parts.Add(Unit("Second", Seconds, language));
        return string.Join(language == "ar" ? "، " : ", ", parts);
    }

    // --- Calendar arithmetic ----------------------------------------------

    private static int FullMonths(DateTime now, DateTime target, bool hijri, int adjustment)
    {
        if (!hijri)
        {
            return (target.Year - now.Year) * 12 + (target.Month - now.Month)
                 - (target.Day < now.Day
                     || (target.Day == now.Day && target.TimeOfDay < now.TimeOfDay) ? 1 : 0);
        }

        var converter = new HijriDateConverter(adjustment);
        var (y1, m1, d1) = converter.Convert(now);
        var (y2, m2, d2) = converter.Convert(target);
        return (y2 - y1) * 12 + (m2 - m1)
             - (d2 < d1 || (d2 == d1 && target.TimeOfDay < now.TimeOfDay) ? 1 : 0);
    }

    private static DateTime AddMonths(DateTime now, int months, bool hijri, int adjustment)
    {
        if (months <= 0)
            return now;

        if (!hijri)
            return now.AddMonths(months);

        // Advance the Hijri day-of-month, clamped to the target month's
        // length (a Hijri month has 29 or 30 days).
        var converter = new HijriDateConverter(adjustment);
        var (year, month, day) = converter.Convert(now);
        var total = (month - 1) + months;
        var targetYear = year + total / 12;
        var targetMonth = total % 12 + 1;

        var calendar = new UmAlQuraCalendar();
        var clamped = Math.Min(day, calendar.GetDaysInMonth(targetYear, targetMonth));
        return converter.ToGregorian(targetYear, targetMonth, clamped) + now.TimeOfDay;
    }

    // --- Words -------------------------------------------------------------

    private static string Unit(string unit, int n, string language) =>
        language == "ar" ? ArabicUnit(unit, n) : EnglishUnit(unit, n);

    private static string ArabicUnit(string unit, int n)
    {
        (string One, string Two, string Few, string Many) = unit switch
        {
            "Month" => ("شهر", "شهران", "{0} أشهر", "{0} شهرًا"),
            "Week" => ("أسبوع", "أسبوعان", "{0} أسابيع", "{0} أسبوعًا"),
            "Day" => ("يوم", "يومان", "{0} أيام", "{0} يومًا"),
            "Hour" => ("ساعة", "ساعتان", "{0} ساعات", "{0} ساعةً"),
            "Minute" => ("دقيقة", "دقيقتان", "{0} دقائق", "{0} دقيقةً"),
            _ => ("ثانية", "ثانيتان", "{0} ثوانٍ", "{0} ثانيةً"),
        };

        // 0 and 11+ use the accusative form; "شهر" / "شهران" carry no
        // placeholder because the number is implied by the word itself.
        var pattern = Math.Abs(n) switch
        {
            1 => One,
            2 => Two,
            >= 3 and <= 10 => Few,
            _ => Many,
        };
        return pattern.Contains('{')
            ? string.Format(CultureInfo.InvariantCulture, pattern, n)
            : pattern;
    }

    private static string EnglishUnit(string unit, int n)
    {
        var name = unit switch
        {
            "Month" => "month",
            "Week" => "week",
            "Day" => "day",
            "Hour" => "hour",
            "Minute" => "minute",
            _ => "second",
        };
        var count = n.ToString(CultureInfo.InvariantCulture);
        var word = Math.Abs(n) == 1 ? name : name + "s";
        return $"{count} {word}";
    }
}
