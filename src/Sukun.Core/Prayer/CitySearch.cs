using System.Globalization;
using System.Text;

namespace Sukun.Core.Prayer;

/// <summary>
/// One canonical, culture-safe search normalization for city names. It removes diacritics (including
/// letters that do not decompose), folds case, treats separators as spaces, and collapses whitespace.
/// Used by every prayer provider and by the location picker so "Siroki Brijeg", "Široki Brijeg",
/// "SIROKI-BRIJEG", and "Široki  Brijeg" all match the same catalog entry.
/// </summary>
public static class CitySearch
{
    /// <summary>Normalizes a city name or query for diacritic-insensitive, case-insensitive matching.</summary>
    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;

        var decomposed = raw.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }
            builder.Append(character);
        }

        var folded = builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();

        // Letters that do not decompose into base + combining mark. Keep this table explicit and
        // lowercase-only because it runs after ToLowerInvariant.
        folded = folded
            .Replace("đ", "d", StringComparison.Ordinal)
            .Replace("ð", "d", StringComparison.Ordinal)
            .Replace("ł", "l", StringComparison.Ordinal)
            .Replace("ø", "o", StringComparison.Ordinal)
            .Replace("æ", "ae", StringComparison.Ordinal)
            .Replace("œ", "oe", StringComparison.Ordinal)
            .Replace("ß", "ss", StringComparison.Ordinal)
            .Replace("þ", "th", StringComparison.Ordinal)
            .Replace("ı", "i", StringComparison.Ordinal);

        var normalized = new StringBuilder(folded.Length);
        var pendingSpace = false;
        foreach (var character in folded)
        {
            if (char.IsWhiteSpace(character)
                || character is '-' or '_' or '.' or '/' or '\'' or '’' or ',')
            {
                pendingSpace = normalized.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                normalized.Append(' ');
                pendingSpace = false;
            }
            normalized.Append(character);
        }

        return normalized.ToString();
    }

    /// <summary>True when the candidate contains the normalized query.</summary>
    public static bool Matches(string? candidate, string? normalizedQuery) =>
        !string.IsNullOrEmpty(normalizedQuery)
        && Normalize(candidate).Contains(normalizedQuery!, StringComparison.Ordinal);

    /// <summary>Official Vaktija.ba names that differ from the common local name.</summary>
    private static readonly Dictionary<string, string[]> Aliases = new(StringComparer.Ordinal)
    {
        ["livno"] = new[] { "hlivno" },
        ["knezevo"] = new[] { "skender vakuf" },
        ["novi grad"] = new[] { "bosanski novi" },
        ["kozarska dubica"] = new[] { "bosanska dubica" },
    };
    /// <summary>
    /// Rank: 0 exact, 1 prefix, 2 contains, 3 country-only. Lower is better.
    /// </summary>
    public static int? Score(string? name, string? country, string? slug, string? normalizedQuery)
    {
        if (string.IsNullOrEmpty(normalizedQuery)) return 0;
        var normalizedName = Normalize(name);
        var normalizedSlug = Normalize(slug?.Replace('-', ' '));
        if (normalizedName == normalizedQuery || normalizedSlug == normalizedQuery) return 0;
        if (normalizedName.StartsWith(normalizedQuery, StringComparison.Ordinal)
            || normalizedSlug.StartsWith(normalizedQuery, StringComparison.Ordinal)) return 1;
        if (normalizedName.Contains(normalizedQuery, StringComparison.Ordinal)
            || normalizedSlug.Contains(normalizedQuery, StringComparison.Ordinal)) return 2;

        var compactName = normalizedName.Replace(" ", string.Empty, StringComparison.Ordinal);
        var compactSlug = normalizedSlug.Replace(" ", string.Empty, StringComparison.Ordinal);
        var compactQuery = normalizedQuery.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (compactName == compactQuery || compactSlug == compactQuery) return 0;
        if (compactName.StartsWith(compactQuery, StringComparison.Ordinal)
            || compactSlug.StartsWith(compactQuery, StringComparison.Ordinal)) return 1;
        if (compactName.Contains(compactQuery, StringComparison.Ordinal)
            || compactSlug.Contains(compactQuery, StringComparison.Ordinal)) return 2;

        if (Normalize(country).Contains(normalizedQuery, StringComparison.Ordinal)) return 3;

        if (Aliases.TryGetValue(normalizedQuery, out var aliases))
        {
            foreach (var alias in aliases)
            {
                var normalizedAlias = Normalize(alias);
                if (normalizedName == normalizedAlias || normalizedSlug == normalizedAlias) return 0;
                if (normalizedName.StartsWith(normalizedAlias, StringComparison.Ordinal)
                    || normalizedSlug.StartsWith(normalizedAlias, StringComparison.Ordinal)) return 1;
                if (normalizedName.Contains(normalizedAlias, StringComparison.Ordinal)
                    || normalizedSlug.Contains(normalizedAlias, StringComparison.Ordinal)) return 2;
            }
        }

        return null;
    }
}
