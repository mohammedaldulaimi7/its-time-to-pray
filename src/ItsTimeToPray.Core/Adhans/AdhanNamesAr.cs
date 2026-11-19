namespace ItsTimeToPray.Core.Adhans;

/// <summary>
/// Arabic display names for the online adhan catalog. The source API only
/// serves Latin text (id/name/muezzin/location), so the Arabic UI reads this
/// table, keyed by the stable entry id. Unknown ids — a future catalog item —
/// fall back to the API's Latin text in the caller.
/// </summary>
public static class AdhanNamesAr
{
    /// <summary>Entry id → (Arabic name, Arabic muezzin).</summary>
    private static readonly Dictionary<string, (string Name, string Muezzin)> Names = new()
    {
        ["1a014366658c"] = ("عبد الباسط عبد الصمد", "عبد الباسط عبد الصمد"),
        ["54944191e2e2"] = ("علي بن أحمد ملا", "علي بن أحمد ملا"),
        ["f5370aa1a7e2"] = ("ياسر الدوسري", "ياسر الدوسري"),
        ["8c052a5edec1"] = ("أحمد الكوردي", "أحمد الكوردي"),
        ["cd17c7200df5"] = ("محمد الدرمداش", "محمد الدرمداش"),
        ["0bf83c80b583"] = ("رابح بن دارة الجزائري", "رابح بن دارة الجزائري"),
        ["45299e6a8a68"] = ("ناصر العبيد", "ناصر العبيد"),
        ["e6ced81e9955"] = ("ناصر العبيد 2", "ناصر العبيد"),
        ["495dea4f4ea5"] = ("حمزة المجالي", "حمزة المجالي"),
        ["c5c12e0cdba9"] = ("الدقلي محمد العلم", "الدقلي محمد العلم"),
        ["8bd66fa73ff9"] = ("محمد صلاح الدين كبارا", "محمد صلاح الدين كبارا"),
        ["c3460e1ab635"] = ("عبد المنيم عبد المعبدي", "عبد المنيم عبد المعبدي"),
        ["af79859edca6"] = ("عبد الله المكناسي", "عبد الله المكناسي"),
        ["3d8ef25160a8"] = ("أخدام بن الميدان", "أخدام بن الميدان"),
        ["290f81d9a73b"] = ("طارق فتح أحمد", "طارق فتح أحمد"),
        ["f30b7631d625"] = ("أحمد الحداد", "أحمد الحداد"),
        ["8e9025f379f2"] = ("محمود النجار", "محمود النجار"),
        ["8ea93508d061"] = ("سامر الصغير", "سامر الصغير"),
        ["edc62005fb50"] = ("بلباسير عبد القادر", "بلباسير عبد القادر"),
        ["6df79edd050f"] = ("محمد إبراهيم", "محمد إبراهيم"),
        ["651e00a18442"] = ("عز الدين عمارنة", "عز الدين عمارنة"),
        ["525b55254e29"] = ("بديع جادو 1", "بديع جادو"),
        ["f0c14e23d534"] = ("بديع جادو 2", "بديع جادو"),
        ["097fd8491db6"] = ("زايد العطية", "زايد العطية"),
        ["12cd996ece7f"] = ("إسلام ياسين", "إسلام ياسين"),
        ["a56ded8b4a29"] = ("أذان 26", string.Empty), // source muezzin is "Unknown"
        ["08008b8fec6c"] = ("عيسى الحقلوي", "عيسى الحقلوي"),
        ["83e17f5db5a7"] = ("محمد عبد الباث", "محمد عبد الباث"),
        ["7a837173da2c"] = ("محمد عبد الحكيم", "محمد عبد الحكيم"),
        ["cb51ad2c0c7e"] = ("منصور زهراني", "منصور زهراني"),
        ["e9bb86af0d30"] = ("محمد رمضان سعد", "محمد رمضان سعد"),
        ["d55c09c3357c"] = ("فايز عبد السلام", "فايز عبد السلام"),
    };

    /// <summary>Latin location → Arabic location ("Unknown" maps to nothing).</summary>
    private static readonly Dictionary<string, string> Locations = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Egypt"] = "مصر",
        ["Mecca, Saudi Arabia"] = "مكة المكرمة، السعودية",
        ["Saudi Arabia"] = "السعودية",
        ["Algeria"] = "الجزائر",
        ["Jordan"] = "الأردن",
        ["Lebanon"] = "لبنان",
        ["Unknown"] = string.Empty,
    };

    /// <summary>
    /// Arabic (name, muezzin) for the entry id, or false when the id is not
    /// in the table — the caller then keeps the API's Latin text.
    /// </summary>
    public static bool TryGet(string id, out string name, out string muezzin)
    {
        if (id is not null && Names.TryGetValue(id, out var pair))
        {
            name = pair.Name;
            muezzin = pair.Muezzin;
            return true;
        }

        name = string.Empty;
        muezzin = string.Empty;
        return false;
    }

    /// <summary>
    /// Arabic location for the API's Latin location text; known places are
    /// translated ("Unknown" becomes empty), anything else passes through.
    /// </summary>
    public static string Location(string? latin) =>
        latin is not null && Locations.TryGetValue(latin, out var arabic) ? arabic : latin ?? string.Empty;
}
