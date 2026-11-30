using ItsTimeToPray.Core.Hijri;

namespace ItsTimeToPray.Core.Occasions;

/// <summary>The occasion a countdown points at, following the Islamic year chain.</summary>
public enum OccasionKind
{
    /// <summary>Start of Ramadan (1 Ramadan).</summary>
    Ramadan,

    /// <summary>Eid al-Fitr (1 Shawwal).</summary>
    EidAlFitr,

    /// <summary>Eid al-Adha (10 Dhul-Hijjah).</summary>
    EidAlAdha,
}

/// <summary>An occasion with its Gregorian date.</summary>
public sealed record IslamicOccasion(OccasionKind Kind, DateOnly Date);

/// <summary>
/// Picks the next stop of the chain the user follows:
/// countdown to Ramadan → during Ramadan countdown to Eid al-Fitr →
/// after Eid al-Fitr countdown to Eid al-Adha → after Eid al-Adha
/// countdown to the next Ramadan. Dates come from the Umm al-Qura table
/// (the calendar Al-awail shows) with the user's Hijri adjustment applied.
/// </summary>
public static class OccasionCalculator
{
    /// <summary>
    /// The first of the three occasions falling strictly after
    /// <paramref name="today"/> — on an occasion's own day the countdown
    /// already points at the next stop of the chain.
    /// </summary>
    public static IslamicOccasion Next(DateTime today, int hijriAdjustment = 0)
    {
        var converter = new HijriDateConverter(hijriAdjustment);
        var (year, month, day) = converter.Convert(today);
        var todayDate = DateOnly.FromDateTime(today);

        var candidates = new (OccasionKind Kind, int Year, int Month, int Day)[]
        {
            (OccasionKind.Ramadan, month < 9 ? year : year + 1, 9, 1),
            (OccasionKind.EidAlFitr, month < 10 ? year : year + 1, 10, 1),
            (OccasionKind.EidAlAdha,
                month < 12 || (month == 12 && day < 10) ? year : year + 1, 12, 10),
        };

        IslamicOccasion? best = null;
        foreach (var (kind, y, m, d) in candidates)
        {
            var date = DateOnly.FromDateTime(converter.ToGregorian(y, m, d));
            if (date <= todayDate)
                continue;
            if (best is null || date < best.Date)
                best = new IslamicOccasion(kind, date);
        }

        // One of the three always lies within the next ~12 months; the
        // fallback only guards against a clock outside the table's range.
        return best ?? new IslamicOccasion(OccasionKind.Ramadan, todayDate.AddYears(1));
    }
}
