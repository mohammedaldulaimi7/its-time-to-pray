using System.Reflection;
using System.Text.Json;

namespace ItsTimeToPray.Core.Content;

/// <summary>
/// One content item: an advice, a hadith or a verse — the Arabic original
/// with its English rendering, and an optional source line (narrator for a
/// hadith, surah/verse number for an ayah) in both languages.
/// </summary>
public sealed record ContentItem(
    [property: System.Text.Json.Serialization.JsonPropertyName("id")] string Id,
    [property: System.Text.Json.Serialization.JsonPropertyName("ar")] string Arabic,
    [property: System.Text.Json.Serialization.JsonPropertyName("en")] string English,
    [property: System.Text.Json.Serialization.JsonPropertyName("srcAr")] string? SourceArabic = null,
    [property: System.Text.Json.Serialization.JsonPropertyName("srcEn")] string? SourceEnglish = null)
{
    /// <summary>The item's text in the given language ("ar" or anything else).</summary>
    public string Text(string language) => language == "ar" ? Arabic : English;

    /// <summary>The item's source line in the given language, or null when it has none.</summary>
    public string? Source(string language)
    {
        var source = language == "ar" ? SourceArabic : SourceEnglish;
        return string.IsNullOrWhiteSpace(source) ? null : source;
    }
}

/// <summary>
/// The three pools of one context (Friday, a Ramadan day/night, an
/// occasion day): advices first, then hadiths, then verses. The pools may
/// be empty — the picker degrades gracefully to whatever exists.
/// </summary>
public sealed class ContentSection
{
    public string Id { get; set; } = string.Empty;
    public List<ContentItem> Tips { get; init; } = [];
    public List<ContentItem> Hadiths { get; init; } = [];
    public List<ContentItem> Verses { get; init; } = [];

    /// <summary>True when the section holds nothing to show.</summary>
    public bool IsEmpty => Tips.Count == 0 && Hadiths.Count == 0 && Verses.Count == 0;

    /// <summary>Every id in the section — used by tests to prove uniqueness.</summary>
    public IEnumerable<string> AllIds =>
        Tips.Concat(Hadiths).Concat(Verses).Select(item => item.Id);
}

/// <summary>
/// The offline content database: one embedded JSON file
/// (Content\daily-content.json) split by context and time of day, plus one
/// embedded plain-text advice file per sacred month (Content\tips-*.txt),
/// loaded once and served by section id ("friday", "ramadanDay",
/// "ramadanNight", "muharram", "rajab", "dhulQidah", "dhulHijjah", and one
/// id per occasion such as "mawlid" or "eidFitr"). Loading is
/// lazy and cached, so the first pick costs one resource read and every
/// later pick is dictionary work only.
/// </summary>
public static class ContentCatalog
{
    private static readonly object Gate = new();
    private static Dictionary<string, ContentSection>? _sections;

    /// <summary>All section ids the database provides.</summary>
    public static IReadOnlyCollection<string> SectionIds =>
        Load().Keys;

    /// <summary>
    /// The section with this id, or null when the database has no such
    /// section — callers treat null as "nothing to show today".
    /// </summary>
    public static ContentSection? Section(string id)
    {
        var sections = Load();
        return sections.TryGetValue(id, out var section) ? section : null;
    }

    /// <summary>Drops the cache; only tests use this.</summary>
    internal static void Reset()
    {
        lock (Gate)
            _sections = null;
    }

    private static Dictionary<string, ContentSection> Load()
    {
        lock (Gate)
        {
            if (_sections is not null)
                return _sections;

            var assembly = Assembly.GetExecutingAssembly();
            var resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("daily-content.json", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("Embedded resource 'daily-content.json' not found.");

            using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Cannot open embedded resource '{resourceName}'.");

            var raw = JsonSerializer.Deserialize<Dictionary<string, ContentSection>>(stream,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidOperationException("Embedded resource 'daily-content.json' is empty.");

            var sections = new Dictionary<string, ContentSection>(StringComparer.Ordinal);
            foreach (var (id, section) in raw)
            {
                section.Id = id;
                sections[id] = section;
            }

            // The month-long advice files: each sacred month becomes its own
            // section for the whole of that month, and Ramadan's advices join
            // its day and night sections — one fresh advice every time the
            // app opens while the month lasts.
            foreach (var (file, id) in MonthTips.SacredMonths)
            {
                var section = MonthTips.ReadSection(file, id);
                if (!section.IsEmpty)
                    sections[id] = section;
            }

            foreach (var id in new[] { "ramadanDay", "ramadanNight" })
            {
                if (sections.TryGetValue(id, out var ramadan))
                    ramadan.Tips.AddRange(MonthTips.ReadTips(
                        MonthTips.RamadanFile, id == "ramadanDay" ? "ramday" : "ramnight"));
            }

            _sections = sections;
            return _sections;
        }
    }
}
