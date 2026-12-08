using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.BoxHarbor.Horizon;

/// <summary>
/// The tags On the Horizon hides by, ported from BoxHarbor's src/lib/genres.ts
/// so a hidden list means the same thing on both sides.
///
/// TMDb has no anime genre: anime is Animation (16) made in Japanese, tagged
/// with the made-up id -1. Overseas tags come from the title's original
/// language and use ids -2 and down. TMDb's own genre ids are positive, so
/// none of these can collide with one.
/// </summary>
public static class Tags
{
    /// <summary>Anime: Japanese-language animation.</summary>
    public const int Anime = -1;

    /// <summary>TMDb's Animation genre.</summary>
    public const int AnimationGenre = 16;

    /// <summary>Overseas tags, each from the original languages it covers.</summary>
    public static readonly IReadOnlyList<OverseasTag> Overseas = new[]
    {
        new OverseasTag(-2, "Korean", new[] { "ko" }),
        new OverseasTag(-3, "Japanese", new[] { "ja" }),
        new OverseasTag(-4, "Chinese", new[] { "zh", "cn" }),
        new OverseasTag(-5, "Indian", new[] { "hi", "ta", "te", "ml", "kn", "bn", "mr", "pa", "gu" }),
        new OverseasTag(-6, "Thai", new[] { "th" }),
        new OverseasTag(-7, "Turkish", new[] { "tr" }),
        new OverseasTag(-8, "Spanish-language", new[] { "es" }),
        new OverseasTag(-9, "French", new[] { "fr" }),
        new OverseasTag(-10, "German", new[] { "de" }),
        new OverseasTag(-11, "Nordic", new[] { "sv", "da", "no", "nb", "nn", "fi", "is" }),
    };

    /// <summary>
    /// The tags behind "Asian titles off": anime and the Korean, Japanese,
    /// Chinese, Indian and Thai overseas tags.
    /// </summary>
    public static readonly int[] Asian = { Anime, -2, -3, -4, -5, -6 };

    /// <summary>
    /// The Dell's rules (anime hidden, BoxHarbor's default) with Asian titles
    /// switched off as well.
    /// </summary>
    public static int[] DefaultHidden => (int[])Asian.Clone();

    /// <summary>
    /// A title's genre ids plus Anime for Japanese animation and the overseas
    /// tag for its original language. Anime isn't also tagged Japanese, so
    /// hiding one doesn't hide the other.
    /// </summary>
    /// <param name="genreIds">TMDb genre ids.</param>
    /// <param name="originalLanguage">TMDb's original_language, e.g. "ko".</param>
    /// <returns>The ids with any made-up tags appended.</returns>
    public static int[] WithTags(IEnumerable<int> genreIds, string? originalLanguage)
    {
        var ids = genreIds.ToList();
        var anime = ids.Contains(AnimationGenre) && string.Equals(originalLanguage, "ja", StringComparison.Ordinal);
        if (anime)
        {
            ids.Add(Anime);
            return ids.ToArray();
        }

        if (!string.IsNullOrEmpty(originalLanguage))
        {
            var overseas = Overseas.FirstOrDefault(t => t.Languages.Contains(originalLanguage, StringComparer.Ordinal));
            if (overseas is not null)
            {
                ids.Add(overseas.Id);
            }
        }

        return ids.ToArray();
    }

    /// <summary>Whether a title carries any tag on the hidden list.</summary>
    /// <param name="tags">The title's tags, from <see cref="WithTags"/>.</param>
    /// <param name="hidden">The hidden list.</param>
    /// <returns>True to leave the title out.</returns>
    public static bool IsHidden(IEnumerable<int> tags, IReadOnlyCollection<int> hidden)
        => tags.Any(hidden.Contains);
}

/// <summary>An overseas tag: a made-up id for a set of original languages.</summary>
/// <param name="Id">The negative id.</param>
/// <param name="Label">What people read.</param>
/// <param name="Languages">ISO 639-1 codes TMDb uses for original_language.</param>
public sealed record OverseasTag(int Id, string Label, string[] Languages);
