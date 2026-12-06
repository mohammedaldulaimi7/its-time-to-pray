using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices.Sensors;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// Acquires the device location and stores it in the settings.
/// Location is strictly optional — the user can always pick a city instead.
/// </summary>
public static class GpsService
{
    public enum Result
    {
        Success,
        Denied,
        Failed
    }

    /// <summary>
    /// A stored fix older than this is silently re-acquired the next time the
    /// home page appears. Without it a single fix would be kept forever, so
    /// moving house (or a poor first fix) would keep the times wrong.
    /// </summary>
    private static readonly TimeSpan FixMaxAge = TimeSpan.FromHours(6);

    /// <summary>
    /// Fixes worse than this are refused rather than stored. One degree of
    /// longitude is four minutes of prayer time, so a 2 km error already costs
    /// ~30 s — beyond that a manual city is the honest answer.
    /// </summary>
    private const double MaxAcceptableAccuracyMeters = 2000;

    /// <summary>Maximum wait for a satellite fix (returns sooner once locked).</summary>
    private static readonly TimeSpan FixTimeout = TimeSpan.FromSeconds(20);

    public static async Task<Result> AcquireAsync()
    {
        try
        {
            if (!await EnsurePermissionAsync())
                return Result.Denied;

            var location = await Geolocation.Default.GetLocationAsync(
                new GeolocationRequest(GeolocationAccuracy.High, FixTimeout));

            if (location is null || IsUnusable(location))
                return Result.Failed;

            Store(location);
            Settings.UseGps = true;
            return Result.Success;
        }
        catch (PermissionException)
        {
            return Result.Denied;
        }
        catch
        {
            return Result.Failed;
        }
    }

    /// <summary>
    /// Best-effort refresh of a stale fix. Silent on purpose: no prompts, no
    /// UI — the permission is already granted because GPS mode is on, and a
    /// failed refresh simply keeps the previous fix.
    /// </summary>
    /// <returns>True when a newer fix replaced the stored coordinates.</returns>
    public static async Task<bool> RefreshIfStaleAsync()
    {
        if (!Settings.UseGps || !Settings.HasGpsFix)
            return false;

        if (DateTime.UtcNow - Settings.GpsFixUtc < FixMaxAge)
            return false;

        try
        {
            if (!await HasPermissionAsync())
                return false;

            var location = await Geolocation.Default.GetLocationAsync(
                new GeolocationRequest(GeolocationAccuracy.High, FixTimeout));

            if (location is null || IsUnusable(location))
                return false;

            var beforeLat = Settings.GpsLatitude;
            var beforeLon = Settings.GpsLongitude;
            Store(location);
            return Settings.GpsLatitude != beforeLat || Settings.GpsLongitude != beforeLon;
        }
        catch
        {
            // Keep the previous fix — a stale position still beats none.
            return false;
        }
    }

    /// <summary>
    /// On Windows location is capability-based (declared in the appxmanifest,
    /// consent handled by the OS), so the MAUI runtime permission check only
    /// exists on the mobile platforms. This variant never prompts — the
    /// background refresh must stay invisible to the user.
    /// </summary>
    public static async Task<bool> HasPermissionAsync()
    {
        if (OperatingSystem.IsWindows())
            return true;

        return await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>()
            == PermissionStatus.Granted;
    }

    /// <summary>Check-and-prompt, for the explicit toggle only.</summary>
    private static async Task<bool> EnsurePermissionAsync()
    {
        if (OperatingSystem.IsWindows())
            return true;

        var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
        if (status != PermissionStatus.Granted)
            status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();

        return status == PermissionStatus.Granted;
    }

    /// <summary>
    /// A fix we would not trust to set the alarm is not stored. An unknown
    /// accuracy is not held against the fix — the high-accuracy request is
    /// the real protection, and refusing it would mean GPS mode simply never
    /// works on providers that omit the field.
    /// </summary>
    private static bool IsUnusable(Location location) =>
        location.Accuracy is { } accuracy && accuracy > MaxAcceptableAccuracyMeters;

    private static void Store(Location location)
    {
        Settings.GpsLatitude = location.Latitude;
        Settings.GpsLongitude = location.Longitude;
        Settings.GpsAccuracyMeters = location.Accuracy ?? double.NaN;
        Settings.GpsFixAtTicks = DateTime.UtcNow.Ticks;
    }
}
