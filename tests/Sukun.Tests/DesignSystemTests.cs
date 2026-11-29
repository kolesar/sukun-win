using System.Globalization;
using System.Xml.Linq;
using System.Xml.XPath;

namespace Sukun.Tests;

/// <summary>
/// Guards the design system itself: every palette must define the same semantic colors, all
/// text/control pairs must meet WCAG AA, and the type ramp must not drop below 12 px.
/// </summary>
public static class DesignSystemTests
{
    private static readonly string[] RequiredColors =
    {
        "Color.Background", "Color.Surface", "Color.SurfaceAlt", "Color.Card", "Color.CardHover",
        "Color.Border", "Color.ControlBorder", "Color.InputBackground", "Color.TextPrimary",
        "Color.TextSecondary", "Color.TextTertiary", "Color.Accent", "Color.AccentHover",
        "Color.AccentPressed", "Color.AccentSoft", "Color.AccentText", "Color.OnAccent",
        "Color.Warm", "Color.WarmSoft", "Color.OnWarm", "Color.Danger", "Color.DangerSoft",
        "Color.Success", "Color.SuccessSoft", "Color.Focus", "Color.FocusInner", "Color.Selection",
        "Color.SelectionText", "Color.OverlayHover", "Color.OverlayPressed",
    };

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
        throw new DirectoryNotFoundException("Repository root not found.");
    }

    private static string PalettePath(string name) =>
        Path.Combine(RepositoryRoot(), "windows", "src", "Sukun.App", "Themes", $"Palette.{name}.xaml");

    private static XDocument Load(string path) => XDocument.Load(path);

    private static Dictionary<string, string> Colors(XDocument document)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return document.Descendants()
            .Where(e => e.Name.LocalName == "Color" && e.Attribute(x + "Key") is not null)
            .ToDictionary(e => e.Attribute(x + "Key")!.Value, e => e.Value.Trim(), StringComparer.Ordinal);
    }

    private static double Luminance(string hex)
    {
        var value = hex.TrimStart('#');
        var r = Convert.ToInt32(value[..2], 16) / 255.0;
        var g = Convert.ToInt32(value.Substring(2, 2), 16) / 255.0;
        var b = Convert.ToInt32(value.Substring(4, 2), 16) / 255.0;
        static double Channel(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        return 0.2126 * Channel(r) + 0.7152 * Channel(g) + 0.0722 * Channel(b);
    }

    private static double Contrast(string foreground, string background)
    {
        var first = Luminance(foreground);
        var second = Luminance(background);
        var lighter = Math.Max(first, second);
        var darker = Math.Min(first, second);
        return (lighter + 0.05) / (darker + 0.05);
    }

    [Test]
    public static void Palettes_Define_The_Same_Semantic_Tokens()
    {
        var light = Colors(Load(PalettePath("Light")));
        var dark = Colors(Load(PalettePath("Dark")));
        var highContrast = Colors(Load(PalettePath("HighContrast")));
        foreach (var key in RequiredColors)
        {
            Assert.True(light.ContainsKey(key), $"light missing {key}");
            Assert.True(dark.ContainsKey(key), $"dark missing {key}");
            Assert.True(highContrast.ContainsKey(key), $"high contrast missing {key}");
            Assert.True(light.ContainsKey("Color." + key["Color.".Length..]), $"{key} mismatch");
        }
    }

    [Test]
    public static void Every_Palette_Meets_Wcag_Aa_For_Text_And_Controls()
    {
        foreach (var name in new[] { "Light", "Dark", "HighContrast" })
        {
            var colors = Colors(Load(PalettePath(name)));
            var pairs = new (string Name, string Foreground, string Background, double Minimum)[]
            {
                ("primary text on background", "Color.TextPrimary", "Color.Background", 4.5),
                ("secondary text on background", "Color.TextSecondary", "Color.Background", 4.5),
                ("tertiary text on background", "Color.TextTertiary", "Color.Background", 4.5),
                ("primary text on card", "Color.TextPrimary", "Color.Card", 4.5),
                ("secondary text on card", "Color.TextSecondary", "Color.Card", 4.5),
                ("tertiary text on card", "Color.TextTertiary", "Color.Card", 4.5),
                ("tertiary text on surface", "Color.TextTertiary", "Color.Surface", 4.5),
                ("tertiary text on subtle surface", "Color.TextTertiary", "Color.SurfaceAlt", 4.5),
                ("accent on background", "Color.Accent", "Color.Background", 3.0),
                ("on-accent text", "Color.OnAccent", "Color.Accent", 4.5),
                ("on-accent hover", "Color.OnAccent", "Color.AccentHover", 4.5),
                ("on-warm text", "Color.OnWarm", "Color.Warm", 4.5),
                ("danger on background", "Color.Danger", "Color.Background", 4.5),
                ("success on background", "Color.Success", "Color.Background", 4.5),
                ("control boundary", "Color.ControlBorder", "Color.InputBackground", 3.0),
                ("focus ring on background", "Color.Focus", "Color.Background", 3.0),
                ("focus ring on card", "Color.Focus", "Color.Card", 3.0),
                ("selection text", "Color.SelectionText", "Color.Selection", 4.5),
            };

            foreach (var pair in pairs)
            {
                var ratio = Contrast(colors[pair.Foreground], colors[pair.Background]);
                Assert.True(ratio >= pair.Minimum,
                    $"{name}: {pair.Name} is {ratio:0.00}:1, needs {pair.Minimum:0.0}:1 " +
                    $"({colors[pair.Foreground]} on {colors[pair.Background]})");
            }
        }
    }

    [Test]
    public static void Accent_Gradient_Text_Meets_Aa()
    {
        foreach (var name in new[] { "Light", "Dark" })
        {
            var document = Load(PalettePath(name));
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var gradient = document.Descendants()
                .First(e => e.Name.LocalName == "LinearGradientBrush"
                            && (string?)e.Attribute(x + "Key") == "Brush.AccentGradient");
            var onAccent = Colors(document)["Color.OnAccent"];
            var stops = gradient.Descendants()
                .Where(e => e.Name.LocalName == "GradientStop")
                .Select(e => (string)e.Attribute("Color")!)
                .ToList();
            Assert.True(stops.Count >= 2, $"{name} gradient needs two stops");
            foreach (var stop in stops)
            {
                var ratio = Contrast(onAccent, stop);
                Assert.True(ratio >= 4.5, $"{name} gradient stop {stop} gives {ratio:0.00}:1 with on-accent text");
            }
        }
    }

    [Test]
    public static void Type_Ramp_Respects_The_Windows_Minimum()
    {
        var document = Load(Path.Combine(RepositoryRoot(), "windows", "src", "Sukun.App", "Themes", "Styles.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        foreach (var styleName in new[] { "Text.Caption", "Text.Eyebrow", "Text.Body" })
        {
            var styles = document.Descendants().Where(e => e.Name.LocalName == "Style").ToList();
            var style = styles.FirstOrDefault(e => (string?)e.Attribute(x + "Key") == styleName)
                ?? throw new Exception($"{styleName} not found; keys: {string.Join(", ", styles.Select(s => (string?)s.Attribute(x + "Key")))}");
            var size = style.Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == "FontSize")
                ?? throw new Exception($"{styleName} has no FontSize setter");
            var value = double.Parse((string)size.Attribute("Value")!, CultureInfo.InvariantCulture);
            Assert.True(value >= 12, $"{styleName} is {value}px; Windows guidance sets 12px regular as the floor");
        }
    }

    [Test]
    public static void Focus_Is_Always_Visible()
    {
        var styles = File.ReadAllText(Path.Combine(RepositoryRoot(), "windows", "src", "Sukun.App", "Themes", "Styles.xaml"));
        Assert.Contains(styles, "x:Key=\"FocusRing\"");
        Assert.False(styles.Contains("FocusVisualStyle\" Value=\"{x:Null}\""), "controls must not remove focus visuals");
        Assert.Contains(styles, "FocusVisualStyle\" Value=\"{StaticResource FocusRing}\"");
    }
}
