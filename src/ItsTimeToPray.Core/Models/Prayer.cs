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

    /// <summary>Localization resource key for the prayer name.</summary>
    public static string NameKey(this Prayer prayer) => $"Prayer_{prayer}";
}
