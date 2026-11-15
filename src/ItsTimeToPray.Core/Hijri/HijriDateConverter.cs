using System.Globalization;

namespace ItsTimeToPray.Core.Hijri;

/// <summary>
/// Converts Gregorian dates to Hijri dates using the platform calendar
/// (astronomical calculation, same as the system clock) with a user-adjustable
/// correction of a few days.
/// </summary>
public sealed class HijriDateConverter
{
    public const int MinAdjustment = -2;
    public const int MaxAdjustment = 2;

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
        var calendar = CreateCalendar();
        return (calendar.GetYear(gregorian), calendar.GetMonth(gregorian), calendar.GetDayOfMonth(gregorian));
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

    private HijriCalendar CreateCalendar() => new() { HijriAdjustment = AdjustmentDays };
}
