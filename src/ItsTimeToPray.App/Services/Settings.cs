using Microsoft.Maui.Storage;
using ItsTimeToPray.Core.Cities;
using ItsTimeToPray.Core.Models;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// All user preferences, stored locally with MAUI Preferences.
/// No account, no cloud — everything stays on the device.
/// </summary>
public static class Settings
{
    // --- Language -----------------------------------------------------------

    /// <summary>"auto" (follow device), "ar" or "en".</summary>
    public static string Language
    {
        get => Preferences.Default.Get("language", "auto");
        set => Preferences.Default.Set("language", value);
    }

    // --- Location -----------------------------------------------------------

    /// <summary>Id of the manually chosen city; empty when GPS mode is used.</summary>
    public static string CityId
    {
        get => Preferences.Default.Get("city_id", string.Empty);
        set => Preferences.Default.Set("city_id", value);
    }

    /// <summary>True = use the device location, false = use the chosen city.</summary>
    public static bool UseGps
    {
        get => Preferences.Default.Get("use_gps", false);
        set => Preferences.Default.Set("use_gps", value);
    }

    /// <summary>Last known device coordinates (NaN until a location fix succeeded).</summary>
    public static double GpsLatitude
    {
        get => Preferences.Default.Get("gps_lat", double.NaN);
        set => Preferences.Default.Set("gps_lat", value);
    }

    public static double GpsLongitude
    {
        get => Preferences.Default.Get("gps_lon", double.NaN);
        set => Preferences.Default.Set("gps_lon", value);
    }

    public static bool HasGpsFix =>
        !double.IsNaN(GpsLatitude) && !double.IsNaN(GpsLongitude);

    // --- Calculation --------------------------------------------------------

    private static readonly CityRepository Cities = new();

    /// <summary>Calculation method id (see <see cref="CalculationMethods"/>).</summary>
    public static string MethodId
    {
        get => Preferences.Default.Get("method", "mwl");
        set => Preferences.Default.Set("method", value);
    }

    /// <summary>True once the user picked a method in the settings explicitly.</summary>
    public static bool MethodChosen
    {
        get => Preferences.Default.Get("method_chosen", false);
        set => Preferences.Default.Set("method_chosen", value);
    }

    /// <summary>
    /// The method actually used for the current place: the stored choice, or —
    /// until the user picks one — the official method of the selected country
    /// (currently Iraq's Diwan of Awqaf), so Iraqi cities show the published
    /// times without any extra step.
    /// </summary>
    public static string EffectiveMethodId
    {
        get
        {
            // An explicit choice always wins (also covers methods stored by
            // older versions, which never set MethodChosen).
            if (MethodChosen || MethodId != CalculationMethods.Default.Id)
                return MethodId;

            var city = !string.IsNullOrEmpty(CityId)
                ? Cities.FindById(CityId)
                : HasGpsFix
                    ? Cities.FindNearest(new GeoCoordinates(GpsLatitude, GpsLongitude))
                    : null;

            return city?.CountryEn == "Iraq" ? CalculationMethods.Iraq.Id : MethodId;
        }
    }

    /// <summary>True = Hanafi Asr (shadow factor 2), false = standard.</summary>
    public static bool HanafiAsr
    {
        get => Preferences.Default.Get("asr_hanafi", false);
        set => Preferences.Default.Set("asr_hanafi", value);
    }

    /// <summary>Manual Hijri correction in days (−2 … +2).</summary>
    public static int HijriAdjustment
    {
        get => Preferences.Default.Get("hijri_adjust", 0);
        set => Preferences.Default.Set("hijri_adjust", Math.Clamp(value, -2, 2));
    }

    public static int GetOffset(Prayer prayer) =>
        Preferences.Default.Get($"offset_{prayer}", 0);

    public static void SetOffset(Prayer prayer, int minutes) =>
        Preferences.Default.Set($"offset_{prayer}", Math.Clamp(minutes, -60, 60));

    /// <summary>Assembles the calculator parameters from the saved settings.</summary>
    public static CalculationParameters BuildParameters() => new()
    {
        Method = CalculationMethods.FindById(EffectiveMethodId) ?? CalculationMethods.Default,
        Asr = HanafiAsr ? AsrMethod.Hanafi : AsrMethod.Standard,
        HighLatitudeRule = HighLatitudeRule.AngleBased,
        Offsets = new PrayerOffsets
        {
            Fajr = GetOffset(Prayer.Fajr),
            Dhuhr = GetOffset(Prayer.Dhuhr),
            Asr = GetOffset(Prayer.Asr),
            Maghrib = GetOffset(Prayer.Maghrib),
            Isha = GetOffset(Prayer.Isha)
        }
    };

    // --- Notifications ------------------------------------------------------

    public static bool NotificationsEnabled
    {
        get => Preferences.Default.Get("notif_enabled", true);
        set => Preferences.Default.Set("notif_enabled", value);
    }

    public static bool GetNotify(Prayer prayer) =>
        Preferences.Default.Get($"notif_{prayer}", true);

    public static void SetNotify(Prayer prayer, bool enabled) =>
        Preferences.Default.Set($"notif_{prayer}", enabled);

    public static bool SoundEnabled
    {
        get => Preferences.Default.Get("notif_sound", true);
        set => Preferences.Default.Set("notif_sound", value);
    }

    public static bool VibrationEnabled
    {
        get => Preferences.Default.Get("notif_vibrate", true);
        set => Preferences.Default.Set("notif_vibrate", value);
    }

    /// <summary>Play the full adhan at prayer time instead of the default beep.</summary>
    public static bool AdhanEnabled
    {
        get => Preferences.Default.Get("notif_adhan", false);
        set => Preferences.Default.Set("notif_adhan", value);
    }

    /// <summary>Minutes before a prayer to remind (0 = at prayer time).</summary>
    public static int ReminderLeadMinutes
    {
        get => Preferences.Default.Get("notif_lead", 0);
        set => Preferences.Default.Set("notif_lead", Math.Clamp(value, 0, 120));
    }

    // --- Adhan sound ---------------------------------------------------------

    /// <summary>
    /// File name of the downloaded adhan currently in use
    /// (in AppDataDirectory/adhans/); empty = the bundled adhan.
    /// </summary>
    public static string CustomAdhanFile
    {
        get => Preferences.Default.Get("adhan_file", string.Empty);
        set => Preferences.Default.Set("adhan_file", value);
    }

    /// <summary>
    /// Platform URI of the selected adhan (Android: where the system can read
    /// it; Windows: empty — the toast resolves the file path itself).
    /// </summary>
    public static string CustomAdhanUri
    {
        get => Preferences.Default.Get("adhan_uri", string.Empty);
        set => Preferences.Default.Set("adhan_uri", value);
    }

    /// <summary>Display name of the selected adhan (muezzin) for the settings line.</summary>
    public static string CustomAdhanName
    {
        get => Preferences.Default.Get("adhan_name", string.Empty);
        set => Preferences.Default.Set("adhan_name", value);
    }

    // --- Fajr adhan (a second slot: the dawn call alone carries
    //     "الصلاة خير من النوم", so it is chosen apart from the adhan of
    //     the other five prayers; empty = the Fajr adhan follows the line
    //     above, which is also the pre-30 behaviour).

    /// <summary>
    /// File name of the downloaded Fajr adhan in use
    /// (in AppDataDirectory/adhans/); empty = no separate Fajr adhan.
    /// </summary>
    public static string FajrAdhanFile
    {
        get => Preferences.Default.Get("fajr_adhan_file", string.Empty);
        set => Preferences.Default.Set("fajr_adhan_file", value);
    }

    /// <summary>Platform URI of the Fajr adhan (Android publish; empty on Windows).</summary>
    public static string FajrAdhanUri
    {
        get => Preferences.Default.Get("fajr_adhan_uri", string.Empty);
        set => Preferences.Default.Set("fajr_adhan_uri", value);
    }

    /// <summary>Display name of the Fajr adhan (muezzin) for the settings line.</summary>
    public static string FajrAdhanName
    {
        get => Preferences.Default.Get("fajr_adhan_name", string.Empty);
        set => Preferences.Default.Set("fajr_adhan_name", value);
    }

    // --- First-run setup ----------------------------------------------------

    /// <summary>
    /// True once the first-run setup screen was finished or skipped — until
    /// then it is shown again on every launch, so the permissions an adhan
    /// needs are never quietly missed.
    /// </summary>
    public static bool SetupDone
    {
        get => Preferences.Default.Get("setup_done", false);
        set => Preferences.Default.Set("setup_done", value);
    }

    // --- Profile: name + gender --------------------------------------------

    /// <summary>Sentinel: the preference was never written.</summary>
    private const string NameUnset = "\u0001";

    /// <summary>
    /// Name to address the user by. Empty = never mention a name. Until it
    /// is stored for the first time, Windows offers the PC user name as a
    /// suggestion (the user can edit or clear it in the settings); Android
    /// stays empty until the setup asks.
    /// </summary>
    public static string UserName
    {
        get
        {
            var stored = Preferences.Default.Get("user_name", NameUnset);
            if (stored != NameUnset)
                return stored;

            if (OperatingSystem.IsWindows())
            {
                var pcName = Environment.UserName;
                return string.IsNullOrWhiteSpace(pcName) ? string.Empty : pcName.Trim();
            }

            return string.Empty;
        }
        set => Preferences.Default.Set("user_name", value?.Trim() ?? string.Empty);
    }

    /// <summary>"male", "female" or empty = not specified (neutral wording).</summary>
    public static string Gender
    {
        get
        {
            var stored = Preferences.Default.Get("gender", string.Empty);
            return stored is "male" or "female" ? stored : string.Empty;
        }
        set => Preferences.Default.Set(
            "gender", value is "male" or "female" ? value : string.Empty);
    }
}
