using ItsTimeToPray.Core.Models;

namespace ItsTimeToPray.Core.Calculations;

/// <summary>Finds the current and the next prayer for a given moment.</summary>
public static class NextPrayerFinder
{
    /// <summary>
    /// Returns the first of the five prayers that is still in the future, looking at
    /// today first and then tomorrow (so after Isha the result is tomorrow's Fajr).
    /// </summary>
    public static NextPrayer? Find(DateTime now, PrayerTimes today, PrayerTimes? tomorrow)
    {
        ArgumentNullException.ThrowIfNull(today);

        foreach (var (prayer, time) in today.FivePrayers())
        {
            if (time is null) continue;
            var at = today.Date.ToDateTime(TimeOnly.FromTimeSpan(time.Value));
            if (at > now)
                return new NextPrayer(prayer, at);
        }

        if (tomorrow is not null)
        {
            foreach (var (prayer, time) in tomorrow.FivePrayers())
            {
                if (time is null) continue;
                return new NextPrayer(prayer, tomorrow.Date.ToDateTime(TimeOnly.FromTimeSpan(time.Value)));
            }
        }

        return null;
    }

    /// <summary>The last of the five prayers whose time has already passed, if any.</summary>
    public static NextPrayer? FindCurrent(DateTime now, PrayerTimes today)
    {
        ArgumentNullException.ThrowIfNull(today);
        NextPrayer? current = null;
        foreach (var (prayer, time) in today.FivePrayers())
        {
            if (time is null) continue;
            var at = today.Date.ToDateTime(TimeOnly.FromTimeSpan(time.Value));
            if (at <= now)
                current = new NextPrayer(prayer, at);
        }

        return current;
    }

    /// <summary>Time remaining until the next prayer, or null when it cannot be determined.</summary>
    public static TimeSpan? Remaining(DateTime now, PrayerTimes today, PrayerTimes? tomorrow) =>
        Find(now, today, tomorrow) is { } next ? next.Time - now : null;
}
