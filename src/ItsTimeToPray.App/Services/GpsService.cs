using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices.Sensors;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// Acquires the device location once and stores it in the settings.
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

    public static async Task<Result> AcquireAsync()
    {
        try
        {
            var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
            if (status != PermissionStatus.Granted)
                status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();

            if (status != PermissionStatus.Granted)
                return Result.Denied;

            var location = await Geolocation.Default.GetLocationAsync(
                new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(10)));

            if (location is null)
                return Result.Failed;

            Settings.GpsLatitude = location.Latitude;
            Settings.GpsLongitude = location.Longitude;
            Settings.UseGps = true;
            return Result.Success;
        }
        catch
        {
            return Result.Failed;
        }
    }
}
