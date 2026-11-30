using System.Globalization;

namespace ItsTimeToPray.Core.Hijri;

/// <summary>
/// Converts Gregorian dates to Hijri dates using the Umm al-Qura calendar —
/// the official Saudi table, the same one Al-awail shows
/// (android.icu.util.IslamicCalendar ISLAMIC_UMALQURA) — with a
/// user-adjustable correction of a few days.
/// The adjustment behaves like HijriCalendar.HijriAdjustment: +1 makes the
/// displayed Hijri date run one day ahead (the date of tomorrow).
/// </summary>
public sealed class HijriDateConverter
{
    public const int MinAdjustment = -2;
    public const int MaxAdjustment = 2;

    private static readonly UmAlQuraCalendar UmmAlQura = new();

    private int _adjustmentDays;

    /// <summary>Manual correction in days (−2 … +2) to match local moon sighting.</summary>
    public int AdjustmentDays
    {
        get => _adjustmentDays;
        set => _adjustmentDays = Math.Clamp(value, MinAdjustment, MaxAdjustment);
    }

    public HijriDateConverter(int adjustmentDays = 0)
    {
        AdjustmentDays = adjustmentDays;
    }

    /// <summary>Hijri year / month / day of the given Gregorian date.</summary>
    public (int Year, int Month, int Day) Convert(DateTime gregorian)
    {
        var shifted = gregorian.AddDays(_adjustmentDays);
        try
        {
            return (UmmAlQura.GetYear(shifted), UmmAlQura.GetMonth(shifted), UmmAlQura.GetDayOfMonth(shifted));
        }
        catch (ArgumentOutOfRangeException)
        {
            // Outside the Umm al-qura table (before 1356 AH): fall back to
            // the astronomical calendar instead of crashing the date line.
            var fallback = new HijriCalendar { HijriAdjustment = _adjustmentDays };
            return (fallback.GetYear(gregorian), fallback.GetMonth(gregorian), fallback.GetDayOfMonth(gregorian));
        }
    }

    /// <summary>
    /// Gregorian date (midnight) of a Hijri day — the inverse of Convert,
    /// honouring the current adjustment: with +1 the displayed day 1 of a
    /// month starts one day earlier.
    /// </summary>
    public DateTime ToGregorian(int year, int month, int day)
    {
        try
        {
            return UmmAlQura.ToDateTime(year, month, day, 0, 0, 0, 0).AddDays(-_adjustmentDays);
        }
        catch (ArgumentOutOfRangeException)
        {
            return new HijriCalendar { HijriAdjustment = _adjustmentDays }
                .ToDateTime(year, month, day, 0, 0, 0, 0);
        }
    }

    /// <summary>
    /// Formats the Gregorian date as a localized Hijri date, e.g.
    /// "15 رجب 1448" (Arabic) or "15 Rajab 1448" (English).
    /// Month names are rendered from fixed tables so the output does not
    /// depend on the ICU/culture calendar support of the host system.
    /// </summary>
    public string Format(DateTime gregorian, string language)
    {
        var (year, month, day) = Convert(gregorian);
        var months = language == "ar" ? ArabicMonthNames : EnglishMonthNames;
        return $"{day} {months[month - 1]} {year}";
    }

    private static readonly string[] EnglishMonthNames =
    {
        "Muharram", "Safar", "Rabi I", "Rabi II", "Jumada I", "Jumada II",
        "Rajab", "Shaban", "Ramadan", "Shawwal", "Zulkadah", "Zulhijjah"
    };

    private static readonly string[] ArabicMonthNames =
    {
        "محرم", "صفر", "ربيع الأول", "ربيع الثاني", "جمادى الأولى", "جمادى الثانية",
        "رجب", "شعبان", "رمضان", "شوال", "ذو القعدة", "ذو الحجة"
    };
}
