namespace ItsTimeToPray.Core.Models;

/// <summary>A geographic position in decimal degrees.</summary>
public readonly record struct GeoCoordinates(double Latitude, double Longitude)
{
    public bool IsValid =>
        Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180;
}

/// <summary>Which shadow factor is used to determine the start of Asr.</summary>
public enum AsrMethod
{
    /// <summary>Standard (Shafi'i, Maliki, Hanbali): shadow factor 1.</summary>
    Standard,

    /// <summary>Hanafi: shadow factor 2.</summary>
    Hanafi
}

/// <summary>How impractical (polar) times are adjusted.</summary>
public enum HighLatitudeRule
{
    /// <summary>Portion of the night equals the method's angle / 60 (adhan "AngleBased").</summary>
    AngleBased
}

/// <summary>A prayer-time calculation method (angles used for Fajr / Isha / Maghrib).</summary>
public sealed record CalculationMethod
{
    public required string Id { get; init; }
    public double FajrAngle { get; init; }
    public double? IshaAngle { get; init; }

    /// <summary>Isha as a fixed number of minutes after Maghrib (e.g. Umm al-Qura: 90).</summary>
    public int? IshaIntervalMinutes { get; init; }

    /// <summary>Non-standard Maghrib angle (e.g. Tehran: 4.5°).</summary>
    public double? MaghribAngle { get; init; }

    /// <summary>
    /// Extra seconds added to the raw sunset when deriving Maghrib, to keep
    /// the displayed minute aligned with reference engines whose solar model
    /// runs slightly later than ours. Measured against Al-awail's published
    /// Mosul table (2021): its raw sunset is +14..+23 s after ours, so on days
    /// where our raw lands in the last ~19 s before a full minute (e.g.
    /// 2026-11-30: 16:52:49) the displayed minute would otherwise flip one
    /// minute earlier than Al-awail's (4:57 vs 4:58). Zero for every method
    /// except Iraq.
    /// </summary>
    public int MaghribDelaySeconds { get; init; }

    /// <summary>
    /// Safety minutes the method's official authority adds on top of the
    /// astronomical times (e.g. Iraq's Diwan: Sunrise −2, Dhuhr +5, Asr +3,
    /// Maghrib +5). Applied before the user's manual offsets.
    /// </summary>
    public PrayerOffsets DefaultOffsets { get; init; } = PrayerOffsets.Zero;

    /// <summary>Localization resource key of the method title.</summary>
    public string NameKey => $"Method_{Id}";
}

/// <summary>Registry of the supported calculation methods.</summary>
public static class CalculationMethods
{
    public static readonly CalculationMethod MuslimWorldLeague =
        new() { Id = "mwl", FajrAngle = 18, IshaAngle = 17 };

    public static readonly CalculationMethod Egyptian =
        new() { Id = "egyptian", FajrAngle = 19.5, IshaAngle = 17.5 };

    public static readonly CalculationMethod UmmAlQura =
        new() { Id = "umm_al_qura", FajrAngle = 18.5, IshaIntervalMinutes = 90 };

    public static readonly CalculationMethod Karachi =
        new() { Id = "karachi", FajrAngle = 18, IshaAngle = 18 };

    public static readonly CalculationMethod Isna =
        new() { Id = "isna", FajrAngle = 15, IshaAngle = 15 };

    public static readonly CalculationMethod Tehran =
        new() { Id = "tehran", FajrAngle = 17.7, IshaAngle = 14, MaghribAngle = 4.5 };

    public static readonly CalculationMethod Dubai =
        new() { Id = "dubai", FajrAngle = 18.2, IshaAngle = 18.2 };

    public static readonly CalculationMethod Kuwait =
        new() { Id = "kuwait", FajrAngle = 18, IshaAngle = 17.5 };

    public static readonly CalculationMethod Qatar =
        new() { Id = "qatar", FajrAngle = 18, IshaIntervalMinutes = 90 };

    public static readonly CalculationMethod Singapore =
        new() { Id = "singapore", FajrAngle = 20, IshaAngle = 18 };

    public static readonly CalculationMethod Turkey =
        new() { Id = "turkey", FajrAngle = 18, IshaAngle = 17 };

    public static readonly CalculationMethod Moonsighting =
        new() { Id = "moonsighting", FajrAngle = 18, IshaAngle = 18 };

    public static readonly CalculationMethod Indonesia =
        new() { Id = "indonesia", FajrAngle = 20, IshaAngle = 18 };

    public static readonly CalculationMethod Morocco =
        new() { Id = "morocco", FajrAngle = 19, IshaAngle = 17 };

    public static readonly CalculationMethod Algeria =
        new() { Id = "algeria", FajrAngle = 18, IshaAngle = 17 };

    /// <summary>
    /// Iraq – Diwan of Sunni Awqaf (ديوان الوقف السني – العراق): the same
    /// angles as MWL (18°/17°) plus the safety minutes of the official Iraqi
    /// calendar (Dhuhr +5, Asr +3, Maghrib +5, Sunrise −2), matching the times
    /// published by the Diwan to within a minute.
    /// Maghrib is +5 (not +4): verified against Al-awail's official Mosul
    /// table (city 1146031, raw sunset + 5) and the user's mosque clock.
    /// <see cref="CalculationMethod.MaghribDelaySeconds"/> = 19 s keeps the
    /// displayed minute identical to Al-awail's on minute-boundary days.
    /// </summary>
    public static readonly CalculationMethod Iraq =
        new()
        {
            Id = "iraq",
            FajrAngle = 18,
            IshaAngle = 17,
            MaghribDelaySeconds = 19,
            DefaultOffsets = new PrayerOffsets { Sunrise = -2, Dhuhr = 5, Asr = 3, Maghrib = 5 }
        };

    /// <summary>Default method: Muslim World League.</summary>
    public static CalculationMethod Default => MuslimWorldLeague;

    /// <summary>All methods, in the order they should be presented to the user.</summary>
    public static IReadOnlyList<CalculationMethod> All { get; } =
    [
        MuslimWorldLeague,
        Egyptian,
        UmmAlQura,
        Karachi,
        Isna,
        Tehran,
        Dubai,
        Kuwait,
        Qatar,
        Iraq,
        Singapore,
        Turkey,
        Moonsighting,
        Indonesia,
        Morocco,
        Algeria
    ];

    public static CalculationMethod? FindById(string? id) =>
        id is null ? null : All.FirstOrDefault(m => m.Id == id);
}

/// <summary>Manual minute adjustments applied on top of the calculated times.</summary>
public sealed record PrayerOffsets
{
    public int Fajr { get; init; }
    public int Sunrise { get; init; }
    public int Dhuhr { get; init; }
    public int Asr { get; init; }
    public int Maghrib { get; init; }
    public int Isha { get; init; }

    public static PrayerOffsets Zero { get; } = new();

    public int Get(Prayer prayer) => prayer switch
    {
        Prayer.Fajr => Fajr,
        Prayer.Sunrise => Sunrise,
        Prayer.Dhuhr => Dhuhr,
        Prayer.Asr => Asr,
        Prayer.Maghrib => Maghrib,
        Prayer.Isha => Isha,
        _ => 0
    };

    public PrayerOffsets With(Prayer prayer, int minutes) => prayer switch
    {
        Prayer.Fajr => this with { Fajr = minutes },
        Prayer.Sunrise => this with { Sunrise = minutes },
        Prayer.Dhuhr => this with { Dhuhr = minutes },
        Prayer.Asr => this with { Asr = minutes },
        Prayer.Maghrib => this with { Maghrib = minutes },
        Prayer.Isha => this with { Isha = minutes },
        _ => this
    };
}

/// <summary>Everything the calculator needs besides date and coordinates.</summary>
public sealed record CalculationParameters
{
    public CalculationMethod Method { get; init; } = CalculationMethods.Default;
    public AsrMethod Asr { get; init; } = AsrMethod.Standard;
    public HighLatitudeRule HighLatitudeRule { get; init; } = HighLatitudeRule.AngleBased;
    public PrayerOffsets Offsets { get; init; } = PrayerOffsets.Zero;
}
