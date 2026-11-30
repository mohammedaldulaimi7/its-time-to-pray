using System.Globalization;
using System.Resources;

namespace ItsTimeToPray.App.Resources.Languages;

/// <summary>
/// Access to the localized UI strings (AppResources.resx / AppResources.ar.resx).
/// The culture is chosen at startup from the saved language preference
/// ("auto" follows the device language) and can be changed at runtime.
/// </summary>
public static class Localizer
{
    private static readonly ResourceManager Manager =
        new("ItsTimeToPray.App.Resources.Languages.AppResources", typeof(Localizer).Assembly);

    /// <summary>The device UI culture, captured before we override anything.</summary>
    public static CultureInfo SystemCulture { get; } = CultureInfo.CurrentUICulture;

    /// <summary>Culture used for the UI right now ("ar" or "en").</summary>
    public static CultureInfo CurrentCulture { get; private set; } = SystemCulture;

    public static bool IsArabic => CurrentCulture.TwoLetterISOLanguageName == "ar";

    /// <summary>Raised after the UI language changed (the shell is rebuilt).</summary>
    public static event EventHandler? CultureChanged;

    public static string Get(string key) =>
        Manager.GetString(key, CurrentCulture) ?? key;

    public static string Format(string key, params object?[] args) =>
        string.Format(CurrentCulture, Get(key), args);

    /// <summary>
    /// Localized string in the profile's gender form. Arabic only: when
    /// the saved gender is female and the key has a "&lt;key&gt;_F" variant
    /// in the Arabic resources, that variant wins — otherwise (English,
    /// male, unset, or no variant) the base key is used. The English
    /// resources never carry "_F" keys, so a missing variant can never
    /// fall back to English text.
    /// </summary>
    public static string GetGendered(string key, string gender)
    {
        if (gender == "female" && IsArabic)
        {
            var variant = Manager.GetString($"{key}_F", CurrentCulture);
            if (variant is not null)
                return variant;
        }

        return Get(key);
    }

    public static string FormatGendered(string key, string gender, params object?[] args) =>
        string.Format(CurrentCulture, GetGendered(key, gender), args);

    /// <summary>
    /// Localized phrase for a number of minutes ("5 minutes" / "5 دقائق",
    /// "دقيقتين" …) using the correct plural rules of the active language.
    /// </summary>
    public static string MinutesPhrase(int minutes)
    {
        minutes = Math.Abs(minutes);
        var key = IsArabic
            ? minutes switch
            {
                1 => "MinutesOne",
                2 => "MinutesTwo",
                <= 10 => "MinutesFew",
                _ => "MinutesMany"
            }
            : minutes == 1 ? "MinutesOne" : "MinutesMany";
        return Format(key, minutes);
    }

    /// <summary>Applies the language preference: "auto", "ar" or "en".</summary>
    public static void ApplyLanguage(string language)
    {
        var culture = language switch
        {
            "ar" => new CultureInfo("ar"),
            "en" => new CultureInfo("en"),
            _ => SystemCulture // follow the device
        };

        if (culture.Name == CurrentCulture.Name)
            return;

        CurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureChanged?.Invoke(null, EventArgs.Empty);
    }
}
