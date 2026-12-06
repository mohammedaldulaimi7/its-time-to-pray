using System.Globalization;
using ItsTimeToPray.Core.Cities;
using ItsTimeToPray.Core.Calculations;
using ItsTimeToPray.Core.Models;
using ItsTimeToPray.Core.Notifications;
using ItsTimeToPray.App.Resources.Languages;

namespace ItsTimeToPray.App.Services;

/// <summary>The resolved place of worship: coordinates + time zone (+ city when chosen manually).</summary>
public sealed record AppLocation(GeoCoordinates Coordinates, string TimeZoneId, string? CityId);

/// <summary>Everything the UI needs to render "now".</summary>
public sealed record DaySnapshot(
    AppLocation Location,
    TimeZoneInfo TimeZone,
    DateTime LocalNow,      // wall clock at the location
    PrayerTimes Today,
    PrayerTimes Tomorrow,
    NextPrayer? Next,
    NextPrayer? Current,
    TimeSpan? Remaining);

/// <summary>A single notification the platform layer has to schedule.</summary>
public sealed record ScheduledNotification(
    int Id,
    DateTime FireAt,        // device-local wall clock
    string Title,
    string Body,
    bool Sound,
    bool Vibrate,
    bool IsPrayerMoment,    // true at prayer time, false for lead-time reminders
    Prayer Prayer,          // which prayer — Fajr alone can pick its own adhan
    bool Friday = false);   // true = Dhuhr on a Friday: its own name and sound slot

/// <summary>
/// Turns the saved settings (manual city or GPS) into concrete prayer times
/// and builds the list of upcoming notifications. All clock arithmetic happens
/// in the time zone of the chosen place, so a city in another country still
/// counts down correctly.
/// </summary>
public sealed class PrayerScheduleService
{
    private readonly CityRepository _cities = new();

    /// <summary>Coordinates and time zone to calculate for, from GPS or the chosen city.</summary>
    public AppLocation ResolveLocation()
    {
        if (Settings.UseGps && Settings.HasGpsFix)
        {
            var coords = new GeoCoordinates(Settings.GpsLatitude, Settings.GpsLongitude);
            return new AppLocation(coords, TimeZoneInfo.Local.Id, null);
        }

        var city = _cities.FindById(Settings.CityId)
                   ?? _cities.FindById("makkah")
                   ?? _cities.All.FirstOrDefault();

        return city is null
            ? new AppLocation(new GeoCoordinates(21.4225, 39.8262), "Asia/Riyadh", null)
            : new AppLocation(new GeoCoordinates(city.Latitude, city.Longitude), city.TimeZoneId, city.Id);
    }

    /// <summary>Display name of the place (city name, or the nearest listed city for GPS).</summary>
    public string GetPlaceName(AppLocation location, string language)
    {
        if (location.CityId is not null)
            return _cities.FindById(location.CityId)?.DisplayName(language)
                   ?? _cities.FindNearest(location.Coordinates)?.DisplayName(language)
                   ?? string.Empty;

        return _cities.FindNearest(location.Coordinates)?.DisplayName(language)
               ?? Localizer.Get("UseGps");
    }

    public static TimeZoneInfo TimeZoneFor(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Local;
        }
    }

    /// <summary>Prayer times of one local date at the location, offsets applied.</summary>
    public PrayerTimes ComputeDay(AppLocation location, TimeZoneInfo timeZone, DateOnly date)
    {
        // Use the offset in effect at local noon: daylight-saving transitions
        // happen in the small hours, so noon always reflects the offset that
        // applies to that day's prayers.
        var noon = new DateTime(date.Year, date.Month, date.Day, 12, 0, 0, DateTimeKind.Unspecified);
        var offsetHours = timeZone.GetUtcOffset(noon).TotalHours;
        return PrayerTimesCalculator.Calculate(date, location.Coordinates, offsetHours, Settings.BuildParameters());
    }

    /// <summary>Current snapshot: today's and tomorrow's times, next prayer, remaining time.</summary>
    public DaySnapshot Snapshot()
    {
        var location = ResolveLocation();
        var timeZone = TimeZoneFor(location.TimeZoneId);
        var localNow = TimeZoneInfo.ConvertTime(DateTime.Now, TimeZoneInfo.Local, timeZone);

        var todayDate = DateOnly.FromDateTime(localNow);
        var today = ComputeDay(location, timeZone, todayDate);
        var tomorrow = ComputeDay(location, timeZone, todayDate.AddDays(1));

        var next = NextPrayerFinder.Find(localNow, today, tomorrow);
        var current = NextPrayerFinder.FindCurrent(localNow, today);
        TimeSpan? remaining = next is { } n ? n.Time - localNow : null;

        return new DaySnapshot(location, timeZone, localNow, today, tomorrow, next, current, remaining);
    }

    /// <summary>
    /// All notifications that should fire in the next three days (today's
    /// remaining ones + the two following days, so one day without opening
    /// the app loses nothing), already localized and converted to the device
    /// clock. Prayer moments whose time has passed are kept for up to two
    /// hours (DeliveryGuard.LateToleranceMs) so an app open right after a
    /// missed alert can still catch up — older ones, and passed reminders,
    /// are left out.
    /// </summary>
    public IReadOnlyList<ScheduledNotification> BuildNotifications(DaySnapshot snapshot)
    {
        var result = new List<ScheduledNotification>();
        if (!Settings.NotificationsEnabled)
            return result;

        var now = DateTime.Now;
        var title = Localizer.Get("AppTitle");
        var sound = Settings.SoundEnabled;
        var vibrate = Settings.VibrationEnabled;
        var lead = Settings.ReminderLeadMinutes;

        var days = new List<PrayerTimes> { snapshot.Today, snapshot.Tomorrow };
        days.Add(ComputeDay(snapshot.Location, snapshot.TimeZone, snapshot.Today.Date.AddDays(2)));

        foreach (var day in days)
        {
            foreach (var (prayer, time) in day.FivePrayers())
            {
                if (time is null || !Settings.GetNotify(prayer))
                    continue;

                var atLocation = day.Date.ToDateTime(TimeOnly.FromTimeSpan(time.Value));
                var atDevice = TimeZoneInfo.ConvertTime(atLocation, snapshot.TimeZone, TimeZoneInfo.Local);

                // Dhuhr on a Friday is the Friday prayer: it announces
                // itself by that name and rings the Friday sound slot.
                var friday = prayer == Prayer.Dhuhr && day.Date.DayOfWeek == DayOfWeek.Friday;

                // Keep prayer moments of the last two hours for the catch-up
                // path (Android posts them on the next app open when they were
                // never claimed); everything older is gone for good.
                if (atDevice <= now
                    && (now - atDevice).TotalMilliseconds > DeliveryGuard.LateToleranceMs)
                    continue;

                // The exact time (to the second) travels with the alert: the
                // user hears the prayer time spoken, and any early/late firing
                // is obvious.
                var timeText = atLocation.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                var nowKey = friday ? "NotifyNow_Friday" : $"NotifyNow_{prayer}";
                result.Add(new ScheduledNotification(
                    MakeId(day.Date, prayer, 0), atDevice, title,
                    $"{Localizer.Get(nowKey)} — {timeText}", sound, vibrate,
                    IsPrayerMoment: true, Prayer: prayer, Friday: friday));

                if (lead <= 0)
                    continue;

                var remindAt = atDevice.AddMinutes(-lead);
                if (remindAt <= now)
                    continue;

                // "صلاة {0} بعد {1}": on a Friday the name is the bare
                // "الجمعة"/"Friday" so the line never repeats itself.
                var prayerName = Localizer.Get(prayer.ReminderNameKey(day.Date));
                var body = Localizer.Format("ReminderLead", prayerName, Localizer.MinutesPhrase(lead));
                result.Add(new ScheduledNotification(
                    MakeId(day.Date, prayer, 1), remindAt, title, body, sound, vibrate,
                    IsPrayerMoment: false, Prayer: prayer, Friday: friday));
            }
        }

        return result;

        static int MakeId(DateOnly date, Prayer prayer, int kind) =>
            date.DayOfYear * 1000 + (int)prayer * 10 + kind;
    }
}
