namespace ItsTimeToPray.Core.Models;

/// <summary>
/// Calculated times for one day. Every value is a time of day (00:00–24:00, local clock)
/// or <c>null</c> when the time does not exist on that day (extreme latitudes).
/// </summary>
public sealed class PrayerTimes
{
    public DateOnly Date { get; }
    public TimeSpan? Fajr { get; }
    public TimeSpan? Sunrise { get; }
    public TimeSpan? Dhuhr { get; }
    public TimeSpan? Asr { get; }
    public TimeSpan? Maghrib { get; }
    public TimeSpan? Isha { get; }

    public PrayerTimes(
        DateOnly date,
        TimeSpan? fajr,
        TimeSpan? sunrise,
        TimeSpan? dhuhr,
        TimeSpan? asr,
        TimeSpan? maghrib,
        TimeSpan? isha)
    {
        Date = date;
        Fajr = fajr;
        Sunrise = sunrise;
        Dhuhr = dhuhr;
        Asr = asr;
        Maghrib = maghrib;
        Isha = isha;
    }

    public TimeSpan? this[Prayer prayer] => prayer switch
    {
        Prayer.Fajr => Fajr,
        Prayer.Sunrise => Sunrise,
        Prayer.Dhuhr => Dhuhr,
        Prayer.Asr => Asr,
        Prayer.Maghrib => Maghrib,
        Prayer.Isha => Isha,
        _ => null
    };

    /// <summary>All six times in chronological order of a normal day.</summary>
    public IEnumerable<(Prayer Prayer, TimeSpan? Time)> InDayOrder()
    {
        foreach (var prayer in PrayerExtensions.DayOrder)
            yield return (prayer, this[prayer]);
    }

    /// <summary>The five prayers (no sunrise) in chronological order.</summary>
    public IEnumerable<(Prayer Prayer, TimeSpan? Time)> FivePrayers()
    {
        foreach (var prayer in PrayerExtensions.FivePrayers)
            yield return (prayer, this[prayer]);
    }

    /// <summary>Applies manual minute offsets and returns a new instance.</summary>
    public PrayerTimes WithOffsets(PrayerOffsets offsets)
    {
        if (offsets == PrayerOffsets.Zero) return this;
        return new PrayerTimes(
            Date,
            Shift(Fajr, offsets.Fajr),
            Shift(Sunrise, offsets.Sunrise),
            Shift(Dhuhr, offsets.Dhuhr),
            Shift(Asr, offsets.Asr),
            Shift(Maghrib, offsets.Maghrib),
            Shift(Isha, offsets.Isha));
    }

    private static TimeSpan? Shift(TimeSpan? value, int minutes)
    {
        if (value is null || minutes == 0) return value;
        // Integer tick arithmetic: a double round-trip through TotalMinutes can
        // lose a tick (e.g. sunrise 06:46:40 − 2 min came out 1 tick short).
        var ticks = value.Value.Ticks + minutes * TimeSpan.TicksPerMinute;
        var day = TimeSpan.TicksPerDay;
        ticks = ((ticks % day) + day) % day; // wrap into [0, 24h)
        return TimeSpan.FromTicks(ticks);
    }
}

/// <summary>The next prayer after a given moment.</summary>
public readonly record struct NextPrayer(Prayer Prayer, DateTime Time);
