namespace ItsTimeToPray.Core.Content;

/// <summary>
/// What one pick shows: a random advice that suits the context, plus a
/// hadith when one is available, otherwise a verse, otherwise nothing —
/// the advice alone. Both picks avoid the ids the caller lists as
/// recently shown, so reopening the app never repeats the last items.
/// </summary>
public sealed record PickedContent(
    ContentItem Tip,
    ContentItem? Extra,
    string? ExtraKind)
{
    /// <summary>ExtraKind value naming a hadith.</summary>
    public const string Hadith = "hadith";

    /// <summary>ExtraKind value naming a verse.</summary>
    public const string Verse = "verse";
}

/// <summary>
/// Chooses the content of one section, following the display priority:
/// an advice (always), then a hadith when one is available, then a verse
/// when no hadith is available, then the advice alone. Ids in
/// <paramref name="recentlyShown"/> are skipped everywhere, so the same
/// text is not shown twice in a row; if the exclusion empties the advice
/// pool the advice may repeat (the card never goes blank), while an
/// exhausted hadith or verse pool simply reads as unavailable and the
/// chain falls through to the next pool.
/// </summary>
public static class ContentPicker
{
    public static PickedContent Pick(
        ContentSection section,
        IReadOnlyCollection<string>? recentlyShown = null,
        Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(section);
        var rng = random ?? Random.Shared;
        var exclude = recentlyShown is { Count: > 0 }
            ? new HashSet<string>(recentlyShown, StringComparer.Ordinal)
            : null;

        var tip = Choose(section.Tips, exclude, rng, exhaustedMeansRepeat: true)
            ?? throw new InvalidOperationException(
                $"Section '{section.Id}' has no advice to show.");

        // The secondary pools behave differently from the advice: when the
        // exclusion leaves no hadith, the priority chain moves down to a
        // verse (and only the advice alone when the verse pool is exhausted
        // too) — a repeat there would block the fallback the priority
        // promises. The advice itself may repeat rather than vanish.
        var hadith = Choose(section.Hadiths, exclude, rng, exhaustedMeansRepeat: false);
        if (hadith is not null)
            return new PickedContent(tip, hadith, PickedContent.Hadith);

        var verse = Choose(section.Verses, exclude, rng, exhaustedMeansRepeat: false);
        return verse is null
            ? new PickedContent(tip, null, null)
            : new PickedContent(tip, verse, PickedContent.Verse);
    }

    /// <summary>
    /// A random item from the pool, skipping the excluded ids. With
    /// <paramref name="exhaustedMeansRepeat"/> an all-excluded pool still
    /// yields an item; otherwise it reads as "nothing available here".
    /// </summary>
    private static ContentItem? Choose(
        IReadOnlyList<ContentItem> pool,
        HashSet<string>? exclude,
        Random rng,
        bool exhaustedMeansRepeat)
    {
        if (pool.Count == 0)
            return null;

        if (exclude is null)
            return pool[rng.Next(pool.Count)];

        var candidates = pool.Where(item => !exclude.Contains(item.Id)).ToArray();
        if (candidates.Length > 0)
            return candidates[rng.Next(candidates.Length)];

        return exhaustedMeansRepeat ? pool[rng.Next(pool.Count)] : null;
    }
}
