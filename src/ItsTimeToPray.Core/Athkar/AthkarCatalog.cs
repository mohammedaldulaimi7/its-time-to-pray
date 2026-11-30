namespace ItsTimeToPray.Core.Athkar;

/// <summary>One remembrance with its Arabic original and English meaning.</summary>
public sealed record Dhikr(string Arabic, string English);

/// <summary>
/// A small offline catalogue of authentic morning and evening adhkar.
/// The home page shows one random item at a time, chosen for the part of
/// the day the app is opened in.
/// </summary>
public static class AthkarCatalog
{
    public static IReadOnlyList<Dhikr> Morning { get; } = new Dhikr[]
    {
        new(
            "أَصْبَحْنَا وَأَصْبَحَ الْمُلْكُ لِلَّهِ، وَالْحَمْدُ لِلَّهِ، لَا إِلَهَ إِلَّا اللَّهُ وَحْدَهُ لَا شَرِيكَ لَهُ، لَهُ الْمُلْكُ وَلَهُ الْحَمْدُ وَهُوَ عَلَى كُلِّ شَيْءٍ قَدِيرٌ",
            "We have entered the morning, and the dominion belongs to Allah. Praise is to Allah. There is no god but Allah alone, without partner; His is the dominion and the praise, and He has power over all things."),
        new(
            "اللَّهُمَّ بِكَ أَصْبَحْنَا، وَبِكَ أَمْسَيْنَا، وَبِكَ نَحْيَا، وَبِكَ نَمُوتُ، وَإِلَيْكَ النُّشُورُ",
            "O Allah, by You we enter the morning and by You we enter the evening, by You we live and by You we die, and to You is the resurrection."),
        new(
            "اللَّهُمَّ أَنْتَ رَبِّي لَا إِلَهَ إِلَّا أَنْتَ، خَلَقْتَنِي وَأَنَا عَبْدُكَ، وَأَنَا عَلَى عَهْدِكَ وَوَعْدِكَ مَا اسْتَطَعْتُ، أَعُوذُ بِكَ مِنْ شَرِّ مَا صَنَعْتُ، أَبُوءُ لَكَ بِنِعْمَتِكَ عَلَيَّ، وَأَبُوءُ بِذَنْبِي فَاغْفِرْ لِي فَإِنَّهُ لَا يَغْفِرُ الذُّنُوبَ إِلَّا أَنْتَ",
            "O Allah, You are my Lord; there is no god but You. You created me and I am Your servant, and I keep Your covenant as much as I can. I seek refuge in You from the evil I have done. I acknowledge Your favour upon me and my sin, so forgive me, for none forgives sins but You."),
        new(
            "رَضِيتُ بِاللَّهِ رَبًّا، وَبِالْإِسْلَامِ دِينًا، وَبِمُحَمَّدٍ صَلَّى اللَّهُ عَلَيْهِ وَسَلَّمَ نَبِيًّا",
            "I am pleased with Allah as my Lord, with Islam as my religion, and with Muhammad (peace be upon him) as my Prophet."),
        new(
            "بِسْمِ اللَّهِ الَّذِي لَا يَضُرُّ مَعَ اسْمِهِ شَيْءٌ فِي الْأَرْضِ وَلَا فِي السَّمَاءِ وَهُوَ السَّمِيعُ الْعَلِيمُ (ثَلَاثًا)",
            "In the name of Allah, with whose name nothing on earth or in heaven can cause harm; He is the All-Hearing, the All-Knowing. (three times)"),
        new(
            "اللَّهُمَّ عَافِنِي فِي بَدَنِي، اللَّهُمَّ عَافِنِي فِي سَمْعِي، اللَّهُمَّ عَافِنِي فِي بَصَرِي، لَا إِلَهَ إِلَّا أَنْتَ",
            "O Allah, grant me well-being in my body, my hearing, and my sight. There is no god but You."),
        new(
            "حَسْبِيَ اللَّهُ لَا إِلَهَ إِلَّا هُوَ، عَلَيْهِ تَوَكَّلْتُ وَهُوَ رَبُّ الْعَرْشِ الْعَظِيمِ (سَبْعَ مَرَّاتٍ)",
            "Allah is sufficient for me; there is no god but Him. In Him I place my trust, and He is the Lord of the Mighty Throne. (seven times)"),
        new(
            "اللَّهُمَّ إِنِّي أَسْأَلُكَ الْعَفْوَ وَالْعَافِيَةَ فِي الدُّنْيَا وَالْآخِرَةِ، اللَّهُمَّ اسْتُرْ عَوْرَاتِي وَآمِنْ رَوْعَاتِي",
            "O Allah, I ask You for pardon and well-being in this world and the next. O Allah, conceal my faults and calm my fears."),
    };

    public static IReadOnlyList<Dhikr> Evening { get; } = new Dhikr[]
    {
        new(
            "أَمْسَيْنَا وَأَمْسَى الْمُلْكُ لِلَّهِ، وَالْحَمْدُ لِلَّهِ، لَا إِلَهَ إِلَّا اللَّهُ وَحْدَهُ لَا شَرِيكَ لَهُ، لَهُ الْمُلْكُ وَلَهُ الْحَمْدُ وَهُوَ عَلَى كُلِّ شَيْءٍ قَدِيرٌ",
            "We have entered the evening, and the dominion belongs to Allah. Praise is to Allah. There is no god but Allah alone, without partner; His is the dominion and the praise, and He has power over all things."),
        new(
            "اللَّهُمَّ بِكَ أَمْسَيْنَا، وَبِكَ أَصْبَحْنَا، وَبِكَ نَحْيَا، وَبِكَ نَمُوتُ، وَإِلَيْكَ الْمَصِيرُ",
            "O Allah, by You we enter the evening and by You we enter the morning, by You we live and by You we die, and to You is the return."),
        new(
            "أَعُوذُ بِكَلِمَاتِ اللَّهِ التَّامَّاتِ مِنْ شَرِّ مَا خَلَقَ (ثَلَاثًا)",
            "I seek refuge in the perfect words of Allah from the evil of what He has created. (three times)"),
        new(
            "أَعُوذُ بِوَجْهِ اللَّهِ الْكَرِيمِ وَكَلِمَاتِ اللَّهِ التَّامَّاتِ مِنْ شَرِّ مَا خَلَقَ (ثَلَاثًا)",
            "I seek refuge in the glorious face of Allah and the perfect words of Allah from the evil of what He has created. (three times)"),
        new(
            "اللَّهُمَّ صَلِّ وَسَلِّمْ عَلَى نَبِيِّنَا مُحَمَّدٍ",
            "O Allah, send prayers and peace upon our Prophet Muhammad."),
        new(
            "سُبْحَانَ اللَّهِ وَبِحَمْدِهِ، سُبْحَانَ اللَّهِ الْعَظِيمِ",
            "Glory be to Allah and praise Him; glory be to Allah, the Magnificent."),
        new(
            "لَا إِلَهَ إِلَّا اللَّهُ وَحْدَهُ لَا شَرِيكَ لَهُ، لَهُ الْمُلْكُ وَلَهُ الْحَمْدُ وَهُوَ عَلَى كُلِّ شَيْءٍ قَدِيرٌ (عَشَرَ مَرَّاتٍ)",
            "There is no god but Allah alone, without partner; His is the dominion and the praise, and He has power over all things. (ten times)"),
        new(
            "سُبْحَانَ اللَّهِ وَبِحَمْدِهِ، عَدَدَ خَلْقِهِ، وَرِضَا نَفْسِهِ، وَزِنَةَ عَرْشِهِ، وَمِدَادَ كَلِمَاتِهِ",
            "Glory be to Allah and praise Him, as many as His creation, as much as His pleasure, as heavy as His Throne, and as much as the ink of His words."),
    };

    /// <summary>
    /// Morning adhkar run from Fajr until Dhuhr (the classic window); the
    /// rest of the day and night — including the small hours — takes the
    /// evening set. Falls back to a clock rule when the prayer times are
    /// unavailable (polar day/night).
    /// </summary>
    public static bool IsMorning(DateTime localNow, TimeSpan? fajr, TimeSpan? dhuhr)
    {
        var time = localNow.TimeOfDay;
        if (fajr is { } f && dhuhr is { } d)
            return time >= f && time < d;

        return time >= TimeSpan.FromHours(6) && time < TimeSpan.FromHours(12);
    }

    /// <summary>One random item of the given part of the day.</summary>
    public static Dhikr Pick(bool morning, Random? random = null)
    {
        var list = morning ? Morning : Evening;
        var source = random ?? Random.Shared;
        return list[source.Next(list.Count)];
    }
}
