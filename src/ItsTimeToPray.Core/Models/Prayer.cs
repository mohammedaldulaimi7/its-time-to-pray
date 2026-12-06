namespace ItsTimeToPray.Core.Models;

/// <summary>
/// The five daily prayers, plus <see cref="Sunrise"/> which is shown for information
/// only and is never used for notifications.
/// </summary>
public enum Prayer
{
    Fajr,
    Sunrise,
    Dhuhr,
    Asr,
    Maghrib,
    Isha
}

public static class PrayerExtensions
{
    /// <summary>The five prayers (sunrise excluded).</summary>
    public static readonly Prayer[] FivePrayers =
    [
        Prayer.Fajr, Prayer.Dhuhr, Prayer.Asr, Prayer.Maghrib, Prayer.Isha
    ];

    /// <summary>Order in which the times occur during a normal day.</summary>
    public static readonly Prayer[] DayOrder =
    [
        Prayer.Fajr, Prayer.Sunrise, Prayer.Dhuhr, Prayer.Asr, Prayer.Maghrib, Prayer.Isha
    ];

    /// <summary>
    /// Localization resource key for the prayer's display name on a given
    /// date: Dhuhr reads as "FridayPrayer" ("صلاة الجمعة") on Fridays and
    /// keeps its own name on every other day.
    /// </summary>
    public static string NameKey(this Prayer prayer, DateOnly date) =>
        IsFridayPrayer(prayer, date) ? "FridayPrayer" : $"{prayer}";

    /// <summary>
    /// Resource key for names that sit inside a template already carrying
    /// "صلاة {0}": on a Friday Dhuhr becomes the bare "الجمعة"/"Friday"
    /// so the reminder never reads "صلاة صلاة الجمعة".
    /// </summary>
    public static string ReminderNameKey(this Prayer prayer, DateOnly date) =>
        IsFridayPrayer(prayer, date) ? "Friday" : $"{prayer}";

    /// <summary>True for the Friday prayer: Dhuhr on a Friday.</summary>
    public static bool IsFridayPrayer(this Prayer prayer, DateOnly date) =>
        prayer == Prayer.Dhuhr && date.DayOfWeek == DayOfWeek.Friday;
}
