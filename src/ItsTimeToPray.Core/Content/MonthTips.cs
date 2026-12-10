using System.Reflection;

namespace ItsTimeToPray.Core.Content;

/// <summary>
/// The month-long advice files: one embedded plain-text file for each of
/// the four sacred months (Muharram, Rajab, Dhul-Qi'dah, Dhul-Hijjah)
/// plus one for Ramadan. Every line holds a single advice written as
/// "Arabic | English", blank lines and lines starting with '#' are
/// skipped, so the file stays readable as plain text while the app shows
/// a fresh advice from it each time it is opened during that month.
/// </summary>
internal static class MonthTips
{
    /// <summary>The sacred months' files and the section each one becomes.</summary>
    internal static readonly (string File, string Id)[] SacredMonths =
    [
        ("tips-muharram.txt", "muharram"),
        ("tips-rajab.txt", "rajab"),
        ("tips-dhul-qidah.txt", "dhulQidah"),
        ("tips-dhul-hijjah.txt", "dhulHijjah"),
    ];

    /// <summary>Ramadan's file; its advices join the day and the night sections.</summary>
    internal const string RamadanFile = "tips-ramadan.txt";

    /// <summary>Reads one file into a whole section under the given id.</summary>
    internal static ContentSection ReadSection(string file, string id)
    {
        var section = new ContentSection { Id = id };
        section.Tips.AddRange(ReadTips(file, id));
        return section;
    }

    /// <summary>
    /// Reads one file's advices. Ids carry <paramref name="idPrefix"/> so the
    /// same Ramadan advice can live in the day and the night section without
    /// ever repeating an id — the tests prove uniqueness across the database.
    /// </summary>
    internal static List<ContentItem> ReadTips(string file, string idPrefix)
    {
        var tips = new List<ContentItem>();
        var lineNo = 0;

        foreach (var raw in ReadLines(file))
        {
            lineNo++;
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
                continue;

            var parts = line.Split('|', 2);
            if (parts.Length != 2 || parts[0].Trim().Length == 0 || parts[1].Trim().Length == 0)
                throw new InvalidOperationException(
                    $"Content\\{file} line {lineNo}: an advice needs both languages, written as 'Arabic | English'.");

            tips.Add(new ContentItem($"{idPrefix}-t{tips.Count + 1}",
                parts[0].Trim(), parts[1].Trim()));
        }

        if (tips.Count == 0)
            throw new InvalidOperationException($"Content\\{file} holds no advice.");

        return tips;
    }

    private static string[] ReadLines(string file)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(file, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Embedded resource '{file}' not found.");

        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Cannot open embedded resource '{resourceName}'.");
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd().Split(["\r\n", "\n"], StringSplitOptions.None);
    }
}
