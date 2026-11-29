using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Sukun.Core.Localization;

namespace Sukun.App.Localization;

/// <summary>
/// Applies a language choice to the whole shell: catalog, fonts, layout direction, and every open
/// (or future) window. One place owns this policy so views never branch on culture themselves.
/// </summary>
public static class LocalizationService
{
    private static bool _windowHandlerRegistered;

    public static string UserCatalogDirectory { get; private set; } = string.Empty;

    public static LanguageInfo Current => Localizer.Instance.CurrentLanguage;

    public static bool IsRightToLeft => Localizer.Instance.IsRightToLeft;

    public static void Initialize(string dataDirectory)
    {
        UserCatalogDirectory = Path.Combine(dataDirectory, "locales");
        Localizer.Install(new Localizer(UserCatalogDirectory));
        RegisterWindowHandler();
    }

    /// <summary>Resolves "system" to the current Windows UI language, then applies it.</summary>
    public static void Apply(string? preference)
    {
        var language = string.Equals(preference, "system", StringComparison.OrdinalIgnoreCase)
            ? AppLanguages.ResolveFromCulture(CultureInfo.CurrentUICulture)
            : AppLanguages.Resolve(preference);

        Localizer.Instance.SetLanguage(language.Code);
        ApplyFonts(language);
        ApplyToOpenWindows();
    }

    /// <summary>Applies direction and font hints to one window (called for every window on load).</summary>
    public static void ApplyToWindow(Window window)
    {
        var direction = IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        window.FlowDirection = direction;
        if (window.Content is FrameworkElement root)
        {
            root.FlowDirection = direction;
        }
    }

    private static void ApplyToOpenWindows()
    {
        var application = Application.Current;
        if (application is null) return;
        foreach (Window window in application.Windows)
        {
            ApplyToWindow(window);
        }
    }

    private static void ApplyFonts(LanguageInfo language)
    {
        var application = Application.Current;
        if (application is null) return;
        application.Resources["Font.UI"] = new FontFamily(language.UiFont);
        application.Resources["Font.Display"] = new FontFamily(language.DisplayFont);
    }

    private static void RegisterWindowHandler()
    {
        if (_windowHandlerRegistered) return;
        _windowHandlerRegistered = true;
        EventManager.RegisterClassHandler(
            typeof(Window),
            FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) =>
            {
                if (sender is Window window) ApplyToWindow(window);
            }));
    }
}
