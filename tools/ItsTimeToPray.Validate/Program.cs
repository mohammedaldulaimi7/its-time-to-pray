using ItsTimeToPray.Core.Calculations;
using ItsTimeToPray.Core.Models;

// Compares our calculator against reference values:
//  - Aladhan API (api.aladhan.com) for UmmAlQura/Egyptian/MWL cases;
//  - calculatorvip (Diwan of Awqaf published calendar) for Iraq, except
//    Dhuhr/Sunrise which follow the user-verified rule (see below).
// Run: dotnet run --project tools/ItsTimeToPray.Validate

var cases = new (string Label, DateOnly Date, double Lat, double Lon, double Offset, CalculationMethod Method, string Reference)[]
{
    ("Makkah  2026-06-15 UmmAlQura", new DateOnly(2026, 6, 15), 21.4225, 39.8262, 3,
        CalculationMethods.UmmAlQura, "04:10 05:38 12:21 15:41 19:04 20:34"),
    ("Cairo   2026-03-20 Egyptian ", new DateOnly(2026, 3, 20), 30.0444, 31.2357, 2,
        CalculationMethods.Egyptian, "04:32 05:59 12:03 15:29 18:06 19:24"),
    ("London  2026-06-21 MWL      ", new DateOnly(2026, 6, 21), 51.5074, -0.1278, 1,
        CalculationMethods.MuslimWorldLeague, "02:31 04:43 13:02 17:25 21:22 23:27"),
    ("Mosul   2026-11-16 MWL      ", new DateOnly(2026, 11, 16), 36.335, 43.118, 3,
        CalculationMethods.MuslimWorldLeague, "05:16 06:45 11:52 14:39 16:59 18:23"),
    ("Mosul   2026-06-21 MWL      ", new DateOnly(2026, 6, 21), 36.335, 43.118, 3,
        CalculationMethods.MuslimWorldLeague, "02:59 04:50 12:09 16:00 19:29 21:12"),
    ("Mosul   2026-12-21 MWL      ", new DateOnly(2026, 12, 21), 36.335, 43.118, 3,
        CalculationMethods.MuslimWorldLeague, "05:43 07:15 12:06 14:38 16:56 18:23"),
    // Iraqi Diwan of Awqaf times as published by calculatorvip (coords 36.345/43.145).
    // Accept Δ ≤ 1 min: the reference rounds while we floor the seconds.
    // Dhuhr/Sunrise are NOT calculatorvip's: the user verified the official
    // rule on 2026-11-17 (Mosul: Dhuhr 11:57, Sunrise 06:44) → Dhuhr = zawal+5
    // (calculatorvip uses +6) and Sunrise = −2 min (calculatorvip uses 0).
    ("Mosul   2026-11-16 Iraq    ", new DateOnly(2026, 11, 16), 36.345, 43.145, 3,
        CalculationMethods.Iraq, "05:16 06:43 11:57 14:41 17:03 18:23"),
    ("Mosul   2026-11-01 Iraq    ", new DateOnly(2026, 11, 1), 36.345, 43.145, 3,
        CalculationMethods.Iraq, "05:03 06:28 11:55 14:51 17:15 18:33"),
    ("Mosul   2026-11-30 Iraq    ", new DateOnly(2026, 11, 30), 36.345, 43.145, 3,
        CalculationMethods.Iraq, "05:28 06:57 12:01 14:37 16:57 18:19"),
    // What the app shows for the saved city: cities.json coords
    // (36.3350/43.1180). Maghrib = raw +5 min +19 s (v24: MaghribDelaySeconds
    // keeps the minute aligned with Al-awail's engine, which runs ~18 s later
    // than ours — e.g. 2026-11-30 both show 4:58). The 2026-11-17 reference is
    // the user's own check of the official calendar: Dhuhr 11:57, Sunrise
    // 06:44 — the anchor of the +5/−2 rule above.
    ("MosulApp 2026-11-17 Iraq   ", new DateOnly(2026, 11, 17), 36.335, 43.118, 3,
        CalculationMethods.Iraq, "05:17 06:44 11:57 14:41 17:03 18:22"),
    ("MosulApp 2026-11-16 Iraq   ", new DateOnly(2026, 11, 16), 36.335, 43.118, 3,
        CalculationMethods.Iraq, "05:16 06:43 11:57 14:41 17:04 18:22"),
};

Console.WriteLine("case                          | ours (Fajr Sunrise Dhuhr Asr Maghrib Isha)   | reference                | max Δ");
Console.WriteLine("-----------------------------+----------------------------------------------+--------------------------+------");

foreach (var (label, date, lat, lon, offset, method, reference) in cases)
{
    var t = PrayerTimesCalculator.Calculate(date, new GeoCoordinates(lat, lon), offset,
        new CalculationParameters { Method = method });

    var ours = string.Join(' ', new[] { t.Fajr, t.Sunrise, t.Dhuhr, t.Asr, t.Maghrib, t.Isha }.Select(F));
    var refParts = reference.Split(' ');
    var deltas = new[] { t.Fajr, t.Sunrise, t.Dhuhr, t.Asr, t.Maghrib, t.Isha }
        .Select((v, i) => v is null ? (int?)null : Math.Abs((int)v.Value.TotalMinutes - MinutesOf(refParts[i])))
        .Where(d => d.HasValue)
        .Select(d => d!.Value)
        .ToList();
    var maxDelta = deltas.Count > 0 ? deltas.Max() : -1;

    Console.WriteLine($"{label} | {ours,-44} | {reference} | {maxDelta,4}m");
}

static string F(TimeSpan? t) => t is null ? "--:--" : $"{(int)t.Value.TotalHours:00}:{t.Value.Minutes:00}";

static int MinutesOf(string hhmm)
{
    var parts = hhmm.Split(':');
    return int.Parse(parts[0]) * 60 + int.Parse(parts[1]);
}
