using ItsTimeToPray.Core.Hijri;

namespace ItsTimeToPray.Core.Occasions;

/// <summary>
/// Every occasion the counter follows, ordered as it falls in the Hijri
/// year: the chain runs New Year → Ashura → Mawlid → Isra → mid-Sha'ban →
/// Ramadan → Eid al-Fitr → Arafah → Eid al-Adha and then wraps into the
/// next lunar year.
/// </summary>
public enum OccasionKind
{
    /// <summary>Islamic New Year (1 Muharram).</summary>
    NewYear,

    /// <summary>Day of Ashura (10 Muharram).</summary>
    Ashura,

    /// <summary>The Prophet's birthday (12 Rabi' al-Awwal).</summary>
    Mawlid,

    /// <summary>Isra and Mi'raj (27 Rajab).</summary>
    Isra,

    /// <summary>Mid-Sha'ban (15 Sha'ban).</summary>
    Shaban,

    /// <summary>Start of Ramadan (1 Ramadan) — a whole-month track, see <see cref="OccasionPhase.Ramadan"/>.</summary>
    Ramadan,

    /// <summary>Eid al-Fitr (1 Shawwal), greeted for three days.</summary>
    EidAlFitr,

    /// <summary>Day of Arafah (9 Dhul-Hijjah).</summary>
    Arafah,

    /// <summary>Eid al-Adha (10 Dhul-Hijjah), greeted for four days.</summary>
    EidAlAdha,
}

/// <summary>
/// One occasion's fixed place in every lunar year: its Hijri month/day
/// and how many days its greeting stays up (the two Eids are multi-day;
/// every other occasion greets for its own day only).
/// </summary>
public sealed record HijriOccasionDate(OccasionKind Kind, int Month, int Day, int GreetingDays);

/// <summary>An occasion with its Gregorian date.</summary>
public sealed record IslamicOccasion(OccasionKind Kind, DateOnly Date);

/// <summary>What the occasion row shows for today.</summary>
public enum OccasionPhase
{
    /// <summary>Ordinary day: a countdown to the next occasion.</summary>
    Countdown,

    /// <summary>
    /// Today falls inside the occasion's own window: the countdown stops
    /// and a greeting stands for the whole window (one day for the plain
    /// occasions, three days for Eid al-Fitr, four for Eid al-Adha).
    /// </summary>
    Greeting,

    /// <summary>
    /// Inside Ramadan: day 1 greets while the countdown to Eid al-Fitr
    /// keeps running, days 2+ name the day of the month and keep counting.
    /// </summary>
    Ramadan,
}

/// <summary>
/// The occasion row's state for one moment: which occasion is on display
/// (<paramref name="Kind"/>), whether it is being counted down to, greeted
/// or tracked day by day, the countdown's target (always the next occasion
/// strictly after today — Eid al-Fitr while Ramadan runs), and the day of
/// Ramadan (1…30, otherwise 0).
/// </summary>
public sealed record OccasionState(
    OccasionKind Kind,
    OccasionPhase Phase,
    IslamicOccasion Next,
    int RamadanDay);

/// <summary>
/// Walks the chain of Hijri occasions: <see cref="Next"/> picks the next
/// stop to count down to, <see cref="StateFor"/> adds the phases that stop
/// the countdown (an occasion's own greeting days, and Ramadan's daily
/// track). Dates come from the Umm al-Qura table (the calendar Al-awail
/// shows) with the user's Hijri adjustment applied.
/// </summary>
public static class OccasionCalculator
{
    /// <summary>
    /// The chain in Hijri-year order. GreetingDays is the length of the
    /// greeting window that starts on the occasion's own day; Ramadan's
    /// window is the whole month and is handled by the month number, so
    /// its entry only fixes the countdown target.
    /// </summary>
    internal static readonly HijriOccasionDate[] Table =
    [
        new(OccasionKind.NewYear, 1, 1, 1),
        new(OccasionKind.Ashura, 1, 10, 1),
        new(OccasionKind.Mawlid, 3, 12, 1),
        new(OccasionKind.Isra, 7, 27, 1),
        new(OccasionKind.Shaban, 8, 15, 1),
        new(OccasionKind.Ramadan, 9, 1, 1),
        new(OccasionKind.EidAlFitr, 10, 1, 3),
        new(OccasionKind.Arafah, 12, 9, 1),
        new(OccasionKind.EidAlAdha, 12, 10, 4),
    ];

    /// <summary>
    /// The first occasion falling strictly after <paramref name="today"/> —
    /// on an occasion's own day the countdown already points at the next
    /// stop of the chain (during Ramadan that is Eid al-Fitr, which is
    /// exactly what the countdown keeps showing).
    /// </summary>
    public static IslamicOccasion Next(DateTime today, int hijriAdjustment = 0)
    {
        var converter = new HijriDateConverter(hijriAdjustment);
        var (year, _, _) = converter.Convert(today);
        var todayDate = DateOnly.FromDateTime(today);

        // Both the rest of this Hijri year and the start of the next one
        // are candidates: between 13 Dhul-Hijjah and 1 Muharram only the
        // next year can hold the answer.
        IslamicOccasion? best = null;
        foreach (var hijriYear in new[] { year, year + 1 })
        foreach (var occasion in Table)
        {
            var date = DateOnly.FromDateTime(converter.ToGregorian(hijriYear, occasion.Month, occasion.Day));
            if (date <= todayDate)
                continue;
            if (best is null || date < best.Date)
                best = new IslamicOccasion(occasion.Kind, date);
        }

        // One of the nine always lies within the next ~12 months; the
        // fallback only guards against a clock outside the table's range.
        return best ?? new IslamicOccasion(OccasionKind.Ramadan, todayDate.AddYears(1));
    }

    /// <summary>
    /// The occasion row's full state: Ramadan's daily track wins first
    /// (its window is the whole month), then any occasion's own greeting
    /// window, otherwise a plain countdown to <see cref="Next"/>.
    /// </summary>
    public static OccasionState StateFor(DateTime today, int hijriAdjustment = 0)
    {
        var converter = new HijriDateConverter(hijriAdjustment);
        var (year, month, _) = converter.Convert(today);
        var todayDate = DateOnly.FromDateTime(today);
        var next = Next(today, hijriAdjustment);

        // 1 Ramadan … the day before 1 Shawwal. Day one greets, the rest
        // of the month names its day — both keep counting to Eid al-Fitr.
        if (month == 9)
        {
            var start = DateOnly.FromDateTime(converter.ToGregorian(year, 9, 1));
            var dayOfMonth = todayDate.DayNumber - start.DayNumber + 1;
            return new OccasionState(OccasionKind.Ramadan, OccasionPhase.Ramadan, next, dayOfMonth);
        }

        // The greeting windows of the plain occasions and of both Eids.
        foreach (var occasion in Table)
        {
            if (occasion.Kind == OccasionKind.Ramadan)
                continue;

            var start = DateOnly.FromDateTime(converter.ToGregorian(year, occasion.Month, occasion.Day));
            if (todayDate >= start && todayDate < start.AddDays(occasion.GreetingDays))
                return new OccasionState(occasion.Kind, OccasionPhase.Greeting, next, 0);
        }

        return new OccasionState(next.Kind, OccasionPhase.Countdown, next, 0);
    }
}
