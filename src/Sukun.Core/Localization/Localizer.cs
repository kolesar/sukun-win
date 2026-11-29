using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Sukun.Core.Localization;

/// <summary>A selectable interface language and its presentation metadata.</summary>
public sealed record LanguageInfo(
    string Code,
    string NativeName,
    string EnglishName,
    bool IsRightToLeft,
    string UiFont,
    string DisplayFont)
{
    public string Label => NativeName == EnglishName ? NativeName : $"{NativeName} ({EnglishName})";
}

/// <summary>
/// The single source of truth for interface languages. Adding a language is additive: drop a
/// <c>strings.xx.json</c> beside the embedded catalogs, register it here, and the UI, formatting,
/// direction, and fonts follow automatically.
/// </summary>
public static class AppLanguages
{
    public const string DefaultCode = "en";

    public static IReadOnlyList<LanguageInfo> All { get; } = new List<LanguageInfo>
    {
        new("en", "English", "English", false, "Segoe UI Variable Text, Segoe UI", "Segoe UI Variable Display, Segoe UI Semibold, Segoe UI"),
        new("bs", "Bosanski", "Bosnian", false, "Segoe UI Variable Text, Segoe UI", "Segoe UI Variable Display, Segoe UI Semibold, Segoe UI"),
        new("de", "Deutsch", "German", false, "Segoe UI Variable Text, Segoe UI", "Segoe UI Variable Display, Segoe UI Semibold, Segoe UI"),
        new("sl", "Slovenščina", "Slovenian", false, "Segoe UI Variable Text, Segoe UI", "Segoe UI Variable Display, Segoe UI Semibold, Segoe UI"),
        new("mk", "Македонски", "Macedonian", false, "Segoe UI Variable Text, Segoe UI", "Segoe UI Variable Display, Segoe UI Semibold, Segoe UI"),
        new("sq", "Shqip", "Albanian", false, "Segoe UI Variable Text, Segoe UI", "Segoe UI Variable Display, Segoe UI Semibold, Segoe UI"),
        new("ar", "العربية", "Arabic", true, "Segoe UI", "Segoe UI Semibold, Segoe UI"),
        new("ur", "اردو", "Urdu", true, "Urdu Typesetting, Nirmala UI, Segoe UI", "Urdu Typesetting, Nirmala UI, Segoe UI Semibold, Segoe UI"),
        new("tr", "Türkçe", "Turkish", false, "Segoe UI Variable Text, Segoe UI", "Segoe UI Variable Display, Segoe UI Semibold, Segoe UI"),
        new("fr", "Français", "French", false, "Segoe UI Variable Text, Segoe UI", "Segoe UI Variable Display, Segoe UI Semibold, Segoe UI"),
    };

    public static LanguageInfo Default => Find(DefaultCode)!;

    public static LanguageInfo? Find(string? code) =>
        All.FirstOrDefault(language => string.Equals(language.Code, code, StringComparison.OrdinalIgnoreCase));

    public static LanguageInfo Resolve(string? code) => Find(code) ?? Default;

    public static bool IsSupported(string? code) => Find(code) is not null;

    /// <summary>Best-effort match for a Windows UI culture, e.g. "bs-Latn-BA" → bs.</summary>
    public static LanguageInfo ResolveFromCulture(CultureInfo? culture)
    {
        var twoLetter = culture?.TwoLetterISOLanguageName;
        return Find(twoLetter) ?? Default;
    }
}

/// <summary>
/// Runtime translator. English is always loaded as the base catalog; the selected language is
/// layered on top, and optional user content packs in <c>%LOCALAPPDATA%\Sukun\locales</c> override
/// both. A missing key falls back to English and finally to the key itself, so a partial
/// translation can never blank the interface.
/// </summary>
public sealed class Localizer : INotifyPropertyChanged
{
    private const string ResourcePrefix = "Sukun.Core.Localization.strings.";
    private readonly ConcurrentDictionary<string, Dictionary<string, string>> _catalogs = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _loadGate = new();
    private readonly string? _userCatalogDirectory;
    private Dictionary<string, string> _current = new(StringComparer.Ordinal);
    private Dictionary<string, string> _english = new(StringComparer.Ordinal);
    private LanguageInfo _language = AppLanguages.Default;

    public Localizer(string? userCatalogDirectory = null)
    {
        _userCatalogDirectory = userCatalogDirectory;
        _english = LoadCatalog(AppLanguages.DefaultCode) ?? new Dictionary<string, string>();
        _current = _english;
    }

    public static Localizer Instance { get; private set; } = new();

    /// <summary>Replaces the process-wide localizer (used by the app at startup and by tests).</summary>
    public static void Install(Localizer localizer) => Instance = localizer;

    public LanguageInfo CurrentLanguage => _language;
    public CultureInfo Culture => _language.Code == AppLanguages.DefaultCode
        ? CultureInfo.GetCultureInfo("en-US")
        : SafeCulture(_language.Code);
    public bool IsRightToLeft => _language.IsRightToLeft;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<LanguageInfo>? LanguageChanged;

    public string this[string key] => Translate(key);

    public string Translate(string key)
    {
        if (string.IsNullOrEmpty(key)) return string.Empty;
        return _current.TryGetValue(key, out var value) && value.Length > 0
            ? value
            : _english.TryGetValue(key, out var english) && english.Length > 0
                ? english
                : key;
    }

    /// <summary>True when the active catalog actually contains the key (not just a fallback).</summary>
    public bool Has(string key) => _current.ContainsKey(key);

    /// <summary>Formats a translated template with the active culture.</summary>
    public string T(string key, params object?[] args)
    {
        var template = Translate(key);
        if (args.Length == 0) return template;
        try
        {
            return string.Format(Culture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    /// <summary>
    /// Content-aware lookup: uses a translated content key when present, otherwise the supplied
    /// source text. Keeps untranslated long-form content readable instead of showing keys.
    /// </summary>
    public string TOr(string key, string fallback, params object?[] args)
    {
        var template = _current.TryGetValue(key, out var value) && value.Length > 0 ? value : fallback;
        if (args.Length == 0) return template;
        try
        {
            return string.Format(Culture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    public void SetLanguage(string? code)
    {
        var language = AppLanguages.Resolve(code);
        if (_language.Code == language.Code && _current.Count > 0)
        {
            return;
        }

        lock (_loadGate)
        {
            _english = LoadCatalog(AppLanguages.DefaultCode) ?? _english;
            _current = language.Code == AppLanguages.DefaultCode
                ? _english
                : MergeCatalogs(_english, LoadCatalog(language.Code));
            _language = language;
        }

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLanguage)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Culture)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRightToLeft)));
        LanguageChanged?.Invoke(this, language);
    }

    private Dictionary<string, string>? LoadCatalog(string code)
    {
        return _catalogs.GetOrAdd(code, key => LoadCatalogCore(key) ?? new Dictionary<string, string>());
    }

    private Dictionary<string, string>? LoadCatalogCore(string code)
    {
        var merged = new Dictionary<string, string>(StringComparer.Ordinal);

        var assembly = typeof(Localizer).Assembly;
        var name = ResourcePrefix + code + ".json";
        using (var stream = assembly.GetManifestResourceStream(name))
        {
            if (stream is not null)
            {
                Merge(merged, Parse(stream));
            }
        }

        if (!string.IsNullOrEmpty(_userCatalogDirectory))
        {
            var userPath = Path.Combine(_userCatalogDirectory, $"strings.{code}.json");
            if (File.Exists(userPath))
            {
                try
                {
                    using var stream = File.OpenRead(userPath);
                    Merge(merged, Parse(stream));
                }
                catch (IOException)
                {
                    // A malformed user pack must never take the interface down.
                }
                catch (JsonException)
                {
                    // Ignored: the embedded catalog remains authoritative.
                }
            }
        }

        return merged.Count == 0 ? null : merged;
    }

    private static Dictionary<string, string> MergeCatalogs(
        Dictionary<string, string> english,
        Dictionary<string, string>? localized)
    {
        var merged = new Dictionary<string, string>(english, StringComparer.Ordinal);
        if (localized is not null)
        {
            foreach (var (key, value) in localized)
            {
                if (!string.IsNullOrEmpty(value)) merged[key] = value;
            }
        }
        return merged;
    }

    private static void Merge(Dictionary<string, string> target, Dictionary<string, string>? source)
    {
        if (source is null) return;
        foreach (var (key, value) in source)
        {
            if (!string.IsNullOrEmpty(key)) target[key] = value;
        }
    }

    private static Dictionary<string, string>? Parse(Stream stream)
    {
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var json = reader.ReadToEnd();
        return JsonSerializer.Deserialize<Dictionary<string, string>>(json);
    }

    private static CultureInfo SafeCulture(string code)
    {
        try
        {
            return CultureInfo.GetCultureInfo(code);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.GetCultureInfo("en-US");
        }
    }
}

/// <summary>Convenience facade so domain types can localize display text without DI plumbing.</summary>
public static class Loc
{
    public static Localizer Instance => Localizer.Instance;
    public static LanguageInfo Current => Localizer.Instance.CurrentLanguage;
    public static CultureInfo Culture => Localizer.Instance.Culture;
    public static bool IsRightToLeft => Localizer.Instance.IsRightToLeft;

    public static string T(string key, params object?[] args) => Localizer.Instance.T(key, args);

    public static string TOr(string key, string fallback, params object?[] args) =>
        Localizer.Instance.TOr(key, fallback, args);
}

/// <summary>
/// Localized view over the exercise and health-fact content. English stays the authored source in
/// code (single source of truth); content packs add keys such as
/// <c>exercise.chin-tucks.instructions</c> without touching code.
/// </summary>
public static class ContentText
{
    public static string ExerciseName(Exercise exercise) =>
        Loc.TOr($"exercise.{exercise.Id}.name", exercise.Name);

    public static string Instructions(Exercise exercise) =>
        Loc.TOr($"exercise.{exercise.Id}.instructions", exercise.Instructions);

    public static string SafetyCue(Exercise exercise) =>
        Loc.TOr($"exercise.{exercise.Id}.safety", exercise.SafetyCue);

    public static string PhaseHeadline(Exercise exercise, ExercisePhase phase) =>
        Loc.TOr($"exercise.{exercise.Id}.phase.{phase.Id}.headline", phase.Headline);

    public static string PhaseCue(Exercise exercise, ExercisePhase phase) =>
        Loc.TOr($"exercise.{exercise.Id}.phase.{phase.Id}.cue", phase.Cue);

    public static string FactText(HealthFact fact) => Loc.TOr($"fact.{fact.Id}.text", fact.Text);
    public static string FactCategory(HealthFact fact) => Loc.TOr($"fact.{fact.Id}.category", fact.Category);
}
