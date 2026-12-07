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

    /// <summary>
    /// UTC ticks of when the stored fix was taken (0 = a fix from an older
    /// version, which is treated as stale and refreshed on the next launch).
    /// </summary>
    public static long GpsFixAtTicks
    {
        get => Preferences.Default.Get("gps_fix_at", 0L);
        set => Preferences.Default.Set("gps_fix_at", value);
    }

    /// <summary>When the stored fix was taken; <see cref="DateTime.MinValue"/> if unknown.</summary>
    public static DateTime GpsFixUtc =>
        GpsFixAtTicks <= 0 ? DateTime.MinValue : new DateTime(GpsFixAtTicks, DateTimeKind.Utc);

    /// <summary>Accuracy radius of the stored fix in metres (NaN when unknown).</summary>
    public static double GpsAccuracyMeters
    {
        get => Preferences.Default.Get("gps_acc", double.NaN);
        set => Preferences.Default.Set("gps_acc", value);
    }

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

    // --- Windows keyboard shortcuts -----------------------------------------

    /// <summary>
    /// Global shortcut that silences the ringing adhan, stored exactly the
    /// way the shortcuts screen displays it ("Ctrl+Alt+A"). Windows only:
    /// an Android app cannot register a global hotkey of its own.
    /// </summary>
    public static string ShortcutStopAdhan
    {
        get => Preferences.Default.Get("shortcut_stop_adhan", "Ctrl+Alt+A");
        set => Preferences.Default.Set("shortcut_stop_adhan", value);
    }

    /// <summary>
    /// Global shortcut that stops the sound this app is playing — the
    /// catalogue preview — stored the way the shortcuts screen shows it.
    /// </summary>
    public static string ShortcutStopSound
    {
        get => Preferences.Default.Get("shortcut_stop_sound", "Ctrl+Alt+S");
        set => Preferences.Default.Set("shortcut_stop_sound", value);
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

    // --- A sound for every prayer ------------------------------------------
    //
    // The Fajr slot above was a special case that has now become the general
    // rule: any prayer may carry its own recording, and any prayer without
    // one keeps the general adhan above. Fajr stays on its original keys —
    // it was the first slot, chosen before the other four were conceivable —
    // so nothing that already works has to migrate; the rest follow the
    // notif_ / offset_ families with "adhan_file_<slot>". A slot is a plain
    // string ("Fajr" … "Isha", plus "Friday" for the Friday prayer), which
    // is what lets the sixth, non-prayer slot share every accessor below.

    /// <summary>The slot of the Friday prayer's own sound.</summary>
    public const string FridaySlot = "Friday";

    /// <summary>Every sound slot, in settings order: the five prayers + Friday.</summary>
    public static readonly string[] AdhanSlots = ["Fajr", "Dhuhr", "Asr", "Maghrib", "Isha", "Friday"];

    /// <summary>This slot's own recording, or "" to follow the general adhan.</summary>
    public static string GetAdhanFile(string slot) =>
        slot == "Fajr"
            ? FajrAdhanFile
            : Preferences.Default.Get($"adhan_file_{slot}", string.Empty);

    public static void SetAdhanFile(string slot, string file)
    {
        if (slot == "Fajr")
            FajrAdhanFile = file;
        else
            Preferences.Default.Set($"adhan_file_{slot}", file);
    }

    /// <summary>Platform URI this slot's recording was published under.</summary>
    public static string GetAdhanUri(string slot) =>
        slot == "Fajr"
            ? FajrAdhanUri
            : Preferences.Default.Get($"adhan_uri_{slot}", string.Empty);

    public static void SetAdhanUri(string slot, string uri)
    {
        if (slot == "Fajr")
            FajrAdhanUri = uri;
        else
            Preferences.Default.Set($"adhan_uri_{slot}", uri);
    }

    /// <summary>Display name of this slot's recording, or "" when it follows the default.</summary>
    public static string GetAdhanName(string slot) =>
        slot == "Fajr"
            ? FajrAdhanName
            : Preferences.Default.Get($"adhan_name_{slot}", string.Empty);

    public static void SetAdhanName(string slot, string name)
    {
        if (slot == "Fajr")
            FajrAdhanName = name;
        else
            Preferences.Default.Set($"adhan_name_{slot}", name);
    }

    /// <summary>
    /// The file this slot actually sounds: its own recording when it has
    /// one, otherwise the general adhan (which itself may be "" = bundled).
    /// </summary>
    public static string AdhanFileFor(string slot)
    {
        var own = GetAdhanFile(slot);
        return own.Length > 0 ? own : CustomAdhanFile;
    }

    /// <summary>
    /// The URI that sound is published under (Android; "" = bundled).
    /// Gated on the *file*, not on the URI: a slot holding its own
    /// recording but a dead publish reads as "" — its channel then falls
    /// back to the bundled adhan rather than borrowing the general adhan's
    /// sound while the channel id still names its file. Slots with no
    /// choice of their own read the general adhan's URI, as they always did.
    /// </summary>
    public static string AdhanUriFor(string slot) =>
        GetAdhanFile(slot).Length > 0 ? GetAdhanUri(slot) : CustomAdhanUri;

    /// <summary>Display name of the sound this slot will play.</summary>
    public static string AdhanNameFor(string slot)
    {
        var own = GetAdhanName(slot);
        return own.Length > 0 ? own : CustomAdhanName;
    }

    /// <summary>The slot a prayer rings from — Friday's Dhuhr is its own slot.</summary>
    public static string SlotFor(Prayer prayer, bool friday) =>
        friday ? FridaySlot : prayer.ToString();

    /// <summary>The sound a prayer rings with: its own (or Friday's) recording, else the general adhan.</summary>
    public static string AdhanFileFor(Prayer prayer, bool friday) =>
        AdhanFileFor(SlotFor(prayer, friday));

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

    /// <summary>UTC ticks of the last update check; 0 = never checked.</summary>
    public static long LastUpdateCheckTicks
    {
        get => Preferences.Default.Get("last_update_check_ticks", 0L);
        set => Preferences.Default.Set("last_update_check_ticks", value);
    }

    // --- Tasbih (electronic prayer beads) -----------------------------------

    /// <summary>
    /// Beads counted in the current round. Stored so closing the app or
    /// restarting the phone never loses a count the user already made.
    /// </summary>
    public static int TasbihCount
    {
        get => Preferences.Default.Get("tasbih_count", 0);
        set => Preferences.Default.Set("tasbih_count", value);
    }

    /// <summary>
    /// Beads that finish one round (33, 99, 100, 1000 …). Zero means no
    /// target: the counter simply keeps counting up.
    /// </summary>
    public static int TasbihTarget
    {
        get => Preferences.Default.Get("tasbih_target", 33);
        set => Preferences.Default.Set("tasbih_target", value);
    }

    /// <summary>Rounds completed since the last reset.</summary>
    public static int TasbihRounds
    {
        get => Preferences.Default.Get("tasbih_rounds", 0);
        set => Preferences.Default.Set("tasbih_rounds", value);
    }
}
