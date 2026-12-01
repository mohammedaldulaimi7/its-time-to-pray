namespace ItsTimeToPray.Core.Adhans;

/// <summary>
/// A genuine Fajr adhan: a recording of the dawn call, which is the only
/// kind that carries "الصلاة خير من النوم" right before the closing
/// takbir — the phrase the user wants at Fajr and cannot get from the
/// general catalog (its 32 entries are ordinary adhans with no Fajr flag).
/// </summary>
/// <param name="Id">Stable id, also the local file name (<id>.mp3).</param>
/// <param name="AudioUrl">Direct MP3 download (checked to be audio/mpeg).</param>
/// <param name="NameAr">Muezzin name in Arabic.</param>
/// <param name="NameEn">Muezzin name in English.</param>
/// <param name="LocationAr">Where he calls from, Arabic (may be empty).</param>
/// <param name="LocationEn">Where he calls from, English (may be empty).</param>
public sealed record FajrAdhan(
    string Id,
    string AudioUrl,
    string NameAr,
    string NameEn,
    string LocationAr,
    string LocationEn)
{
    /// <summary>The muezzin's name in the given language.</summary>
    public string Name(bool arabic) => arabic ? NameAr : NameEn;

    /// <summary>The location in the given language (empty when unknown).</summary>
    public string Location(bool arabic) => arabic ? LocationAr : LocationEn;
}

/// <summary>
/// The fixed table of Fajr adhans offered in the browse list. They sit
/// beside the online catalog rather than inside it: the serving API
/// (alfurqan.online) has no Fajr field at all, so "who calls the Fajr adhan"
/// is answered here, from recordings that are Fajr by title at the source
/// (archive.org). Pure data — no network lives in the Core.
/// </summary>
public static class FajrAdhanCatalog
{
    public static IReadOnlyList<FajrAdhan> All { get; } = new FajrAdhan[]
    {
        new(
            "fajr_ali_mulla",
            "https://archive.org/download/MakkahFajrAdhan6913SheikhAliMullah/" +
            "Makkah%20Fajr%20Adhan%206-9-13%20Sheikh%20Ali%20Mullah.mp3",
            "الشيخ علي ملا",
            "Sheikh Ali Mulla",
            "مكة المكرمة، السعودية",
            "Makkah, Saudi Arabia"),
        new(
            "fajr_yunus_khoja",
            "https://archive.org/download/MakkahAdhanAl-fajr5-9-13SheikhYunusKhoja/" +
            "MakkahAdhanAl-fajr5-9-13SheikhYunusKhoja.mp3",
            "الشيخ يونس خوجة",
            "Sheikh Yunus Khoja",
            "مكة المكرمة، السعودية",
            "Makkah, Saudi Arabia"),
        new(
            "fajr_sunbul",
            "https://archive.org/download/31813MadinahFajrAdhanSheikhSunbul/" +
            "31-8-13%20Madinah%20Fajr%20Adhan%20Sheikh%20Sunbul.mp3",
            "الشيخ سنبل",
            "Sheikh Sunbul",
            "المدينة المنورة، السعودية",
            "Madinah, Saudi Arabia"),
        new(
            "fajr_zahrani",
            "https://archive.org/download/adhan_fajr_mansour_zahrani/adhan_fajr_mansour_zahrani.mp3",
            "منصور زهراني",
            "Mansour Zahrani",
            string.Empty,
            "Unknown"),
        new(
            "fajr_afasy",
            "https://archive.org/download/landfr/Athan-alFajer.mp3",
            "مشاري راشد العفاسي",
            "Mishary Rashid Alafasy",
            "الكويت",
            "Kuwait"),
        new(
            "fajr_bukhari",
            "https://archive.org/download/adhan-past/AZHAN_M1.mp3",
            "عصام البخاري",
            "Issam Al-Bukhari",
            string.Empty,
            "Unknown"),
    };

    /// <summary>The entry with this id, or false — also the check for "is a Fajr adhan".</summary>
    public static bool TryGet(string? id, out FajrAdhan adhan)
    {
        if (id is not null)
        {
            foreach (var entry in All)
            {
                if (entry.Id == id)
                {
                    adhan = entry;
                    return true;
                }
            }
        }

        adhan = null!;
        return false;
    }

    /// <summary>True when the id names a Fajr adhan of this table.</summary>
    public static bool IsFajr(string? id) => TryGet(id, out _);

    /// <summary>Where this id's MP3 is downloaded from (empty when not a Fajr id).</summary>
    public static string AudioUrl(string? id) => TryGet(id, out var adhan) ? adhan.AudioUrl : string.Empty;
}
