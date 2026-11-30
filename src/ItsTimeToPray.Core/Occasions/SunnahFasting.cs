using ItsTimeToPray.Core.Hijri;

namespace ItsTimeToPray.Core.Occasions;

/// <summary>
/// The sunnah fasts an app can remind about: Monday/Thursday, the white
/// days (13–15 of every Hijri month), Ashura (10 Muharram), Arafah
/// (9 Dhul-Hijjah) and Ramadan itself. Results are resource keys so the
/// UI decides the wording.
/// </summary>
public static class SunnahFasting
{
    /// <summary>
    /// Resource key of the most specific fast on <paramref name="date"/>,
    /// or an empty string when the day has no fast.
    /// </summary>
    public static string KeyFor(DateOnly date, int hijriAdjustment = 0)
    {
        var (year, month, day) = new HijriDateConverter(hijriAdjustment)
            .Convert(date.ToDateTime(TimeOnly.MinValue));

        // During Ramadan every day is a fast — the generic sunnah keys
        // would only confuse.
        if (month == 9)
            return "FastingRamadan";

        if (month == 1 && day == 10)
            return "FastingAshura";

        if (month == 12 && day == 9)
            return "FastingArafah";

        if (day is 13 or 14 or 15)
            return "FastingBidh";

        return date.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Thursday
            ? "FastingMonThu"
            : string.Empty;
    }

    /// <summary>
    /// The next sunnah fast on or after <paramref name="today"/>. Monday
    /// and Thursday alone guarantee a hit within four days, so the default
    /// look-ahead window of three weeks is only a safety net.
    /// </summary>
    public static (DateOnly Date, string Key)? FindNext(
        DateOnly today, int hijriAdjustment = 0, int lookAheadDays = 21)
    {
        for (var i = 0; i <= lookAheadDays; i++)
        {
            var date = today.AddDays(i);
            var key = KeyFor(date, hijriAdjustment);
            if (key.Length > 0)
                return (date, key);
        }

        return null;
    }
}
