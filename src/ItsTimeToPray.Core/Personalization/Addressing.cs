namespace ItsTimeToPray.Core.Personalization;

/// <summary>
/// Addresses the user by name and — in Arabic — in the right grammatical
/// gender. The name is optional: empty means the app never mentions one.
/// English has no gendered verb forms, so only the name is inserted there.
/// </summary>
public static class Addressing
{
    public const string Male = "male";
    public const string Female = "female";

    /// <summary>
    /// Resource key of the greeting for the given part of the day. Arabic
    /// has masculine/feminine forms ("أهلاً بك" / "أهلاً بكِ"); English
    /// uses one neutral line for both.
    /// </summary>
    public static string GreetingKey(bool morning, string gender, string language)
    {
        var period = morning ? "Greeting_Morning" : "Greeting_Evening";
        if (language != "ar" || gender is not (Male or Female))
            return period;

        return gender == Female ? period + "_F" : period + "_M";
    }

    /// <summary>
    /// The greeting's own part of day — deliberately independent of the
    /// athkar window: "صباح الخير" runs from midnight (00:00) to noon
    /// (12:00), "مساء الخير" from noon to midnight (the clock rule the
    /// user chose: it must read "morning" at 00:00–02:00, and "evening"
    /// from the afternoon onwards). Morning athkar stay Fajr → Dhuhr.
    /// </summary>
    public static bool IsGreetingMorning(DateTime localNow) => localNow.Hour < 12;

    /// <summary>
    /// Puts the user's name in front of <paramref name="body"/> ("يا محمد، "
    /// in Arabic, "Mohamed, " in English) and — when
    /// <paramref name="remindToday"/> and a gender is known — appends the
    /// gendered "don't forget" tail. A blank name changes nothing.
    /// </summary>
    public static string Personalize(
        string body, string name, string gender, string language, bool remindToday)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length > 0)
        {
            var vocative = language == "ar" ? $"يا {trimmed}، " : $"{trimmed}, ";
            body = vocative + body;
        }

        if (remindToday && gender is Male or Female)
            body += ReminderTail(gender, language);

        return body;
    }

    /// <summary>" — لا تنسَ" (masculine) / " — لا تنسي" (feminine); English one form.</summary>
    private static string ReminderTail(string gender, string language) =>
        language == "ar"
            ? gender == Female ? " — لا تنسي" : " — لا تنسَ"
            : " — don't forget";
}
