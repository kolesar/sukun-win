using System.Text.RegularExpressions;
using Sukun.Core;
using Sukun.Core.Localization;

namespace Sukun.Tests;

public static class LocalizationTests
{
    private static readonly Regex Placeholder = new(@"\{(\d+)(?::[^}]*)?\}", RegexOptions.Compiled);

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "windows", "src", "Sukun.App")))
            {
                return directory.FullName;
            }
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the repository root from the test output folder.");
    }

    private static IEnumerable<(string Key, string Value)> EnglishEntries(Localizer localizer)
    {
        var previous = localizer.CurrentLanguage.Code;
        localizer.SetLanguage("en");
        var keys = CatalogKeys();
        foreach (var key in keys)
        {
            yield return (key, localizer.Translate(key));
        }
        localizer.SetLanguage(previous);
    }

    private static IReadOnlyList<string> CatalogKeys()
    {
        // The English catalog is the single source of truth; read it from the repository so the test
        // also validates that the file is valid JSON and complete.
        var path = Path.Combine(RepositoryRoot(), "windows", "src", "Sukun.Core", "Localization", "strings.en.json");
        var json = File.ReadAllText(path);
        using var document = System.Text.Json.JsonDocument.Parse(json);
        return document.RootElement.EnumerateObject().Select(p => p.Name).ToList();
    }

    [Test]
    public static void Every_Requested_Language_Is_Registered_With_Direction_And_Font()
    {
        var expected = new[] { "en", "bs", "de", "sl", "mk", "sq", "ar", "ur", "tr", "fr" };
        foreach (var code in expected)
        {
            var language = AppLanguages.Find(code);
            Assert.NotNull(language, $"language {code} missing");
            Assert.True(language!.UiFont.Length > 0, $"{code} needs a UI font");
        }
        Assert.True(AppLanguages.Find("ar")!.IsRightToLeft, "Arabic must be RTL");
        Assert.True(AppLanguages.Find("ur")!.IsRightToLeft, "Urdu must be RTL");
        Assert.False(AppLanguages.Find("de")!.IsRightToLeft, "German must be LTR");
    }

    [Test]
    public static void Every_Language_Covers_Every_English_Key()
    {
        var localizer = new Localizer();
        Localizer.Install(localizer);
        var keys = CatalogKeys();
        var missing = new List<string>();

        foreach (var language in AppLanguages.All)
        {
            localizer.SetLanguage(language.Code);
            foreach (var key in keys)
            {
                if (!localizer.Has(key) || localizer.Translate(key) == key)
                {
                    missing.Add($"{language.Code}:{key}");
                }
            }
        }

        Assert.True(missing.Count == 0,
            $"{missing.Count} untranslated keys, first: {string.Join(", ", missing.Take(12))}");
        localizer.SetLanguage("en");
    }

    [Test]
    public static void Placeholders_Match_The_English_Template()
    {
        var localizer = new Localizer();
        Localizer.Install(localizer);
        localizer.SetLanguage("en");
        var english = CatalogKeys().ToDictionary(key => key, key => localizer.Translate(key));

        var problems = new List<string>();
        foreach (var language in AppLanguages.All.Where(l => l.Code != "en"))
        {
            localizer.SetLanguage(language.Code);
            foreach (var (key, template) in english)
            {
                var translated = localizer.Translate(key);
                var expected = Placeholder.Matches(template).Select(m => m.Value).ToList();
                var actual = Placeholder.Matches(translated).Select(m => m.Value).ToList();
                if (!expected.SequenceEqual(actual))
                {
                    problems.Add($"{language.Code}:{key} expected [{string.Join(",", expected)}] got [{string.Join(",", actual)}]");
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join(" | ", problems.Take(8)));
        localizer.SetLanguage("en");
    }

    [Test]
    public static void Xaml_Uses_Only_Known_Keys()
    {
        var localizer = new Localizer();
        Localizer.Install(localizer);
        localizer.SetLanguage("en");
        var root = Path.Combine(RepositoryRoot(), "windows", "src", "Sukun.App");
        var keyPattern = new Regex(@"\{loc:Tr\s+([^\}\s]+)\}", RegexOptions.Compiled);
        var unknown = new List<string>();

        foreach (var file in Directory.EnumerateFiles(root, "*.xaml", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
            var text = File.ReadAllText(file);
            foreach (Match match in keyPattern.Matches(text))
            {
                var key = match.Groups[1].Value;
                if (!localizer.Has(key)) unknown.Add($"{Path.GetFileName(file)}:{key}");
            }
        }

        Assert.True(unknown.Count == 0, $"Unknown localization keys: {string.Join(", ", unknown.Take(10))}");
    }

    [Test]
    public static void Code_Uses_Only_Known_Keys()
    {
        var localizer = new Localizer();
        Localizer.Install(localizer);
        localizer.SetLanguage("en");
        var root = Path.Combine(RepositoryRoot(), "windows", "src");
        var keyPattern = new Regex(@"\bLoc\.T\(""([^""]+)""", RegexOptions.Compiled);
        var unknown = new List<string>();

        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
            foreach (Match match in keyPattern.Matches(File.ReadAllText(file)))
            {
                var key = match.Groups[1].Value;
                if (!localizer.Has(key)) unknown.Add($"{Path.GetFileName(file)}:{key}");
            }
        }

        Assert.True(unknown.Count == 0, $"Unknown localization keys: {string.Join(", ", unknown.Take(10))}");
    }

    [Test]
    public static void Bosnian_Content_Pack_Covers_Exercises_And_Facts()
    {
        var localizer = new Localizer();
        Localizer.Install(localizer);
        localizer.SetLanguage("bs");

        var missing = new List<string>();
        foreach (var exercise in ExerciseLibrary.Exercises)
        {
            if (!localizer.Has($"exercise.{exercise.Id}.name")) missing.Add(exercise.Id + ".name");
            if (!localizer.Has($"exercise.{exercise.Id}.instructions")) missing.Add(exercise.Id + ".instructions");
            if (!localizer.Has($"exercise.{exercise.Id}.safety")) missing.Add(exercise.Id + ".safety");
            foreach (var phase in exercise.Phases)
            {
                if (!localizer.Has($"exercise.{exercise.Id}.phase.{phase.Id}.headline"))
                {
                    missing.Add($"{exercise.Id}.{phase.Id}.headline");
                }
                if (!localizer.Has($"exercise.{exercise.Id}.phase.{phase.Id}.cue"))
                {
                    missing.Add($"{exercise.Id}.{phase.Id}.cue");
                }
            }
        }
        foreach (var fact in HealthFactLibrary.Facts)
        {
            if (!localizer.Has($"fact.{fact.Id}.text")) missing.Add(fact.Id + ".text");
        }

        Assert.True(missing.Count == 0, $"Bosnian content gaps: {string.Join(", ", missing.Take(12))}");
        Assert.NotEqual("Glide your chin straight back", ContentText.PhaseHeadline(
            ExerciseLibrary.WithId("chin-tucks")!,
            ExerciseLibrary.WithId("chin-tucks")!.Phases[0]));
        localizer.SetLanguage("en");
    }

    [Test]
    public static void Missing_Content_Falls_Back_To_Source_Language()
    {
        var localizer = new Localizer();
        Localizer.Install(localizer);
        localizer.SetLanguage("de");
        var exercise = ExerciseLibrary.WithId("chin-tucks")!;
        Assert.Equal(exercise.Instructions, ContentText.Instructions(exercise));
        Assert.Equal("nosuch.key", localizer.Translate("nosuch.key"));
        Assert.Equal("fallback", localizer.TOr("nosuch.key", "fallback"));
    }
}
