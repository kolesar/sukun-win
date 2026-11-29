namespace Sukun.Core.Prayer;

/// <summary>
/// The one rule for Dhikr presentation: the remembrance follows the app language. Arabic shows the
/// Arabic script alone; every other app language shows the Arabic original, its transliteration, and
/// the meaning in that language. There is deliberately no separate Dhikr language setting.
/// </summary>
public static class DhikrPresentation
{
    public static bool IsArabicOnly(string? languageCode) =>
        string.Equals((languageCode ?? string.Empty).Trim(), "ar", StringComparison.OrdinalIgnoreCase);

    public static bool ShowTransliteration(string? languageCode) => !IsArabicOnly(languageCode);

    public static bool ShowMeaning(string? languageCode) => !IsArabicOnly(languageCode);

    public static bool ShowGuidance(string? languageCode) => !IsArabicOnly(languageCode);

    public static string? Meaning(DhikrItem item, string? languageCode) =>
        item.Translation(languageCode);
}
