using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using Sukun.Core.Localization;

namespace Sukun.App.Localization;

/// <summary>
/// XAML markup extension resolving a catalog key through the live <see cref="Localizer"/>.
/// Returns a binding keyed on the current language, so switching language updates every open window
/// without rebuilding the visual tree.
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TrExtension : MarkupExtension
{
    public TrExtension()
    {
    }

    public TrExtension(string key) => Key = key;

    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new Binding
        {
            Source = Localizer.Instance,
            Path = new PropertyPath(nameof(Localizer.CurrentLanguage)),
            Converter = TranslateConverter.Shared,
            ConverterParameter = Key,
            Mode = BindingMode.OneWay,
        };
        return binding.ProvideValue(serviceProvider);
    }
}

/// <summary>Turns the active language value into the translated string for one key.</summary>
public sealed class TranslateConverter : IValueConverter
{
    public static TranslateConverter Shared { get; } = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        Localizer.Instance.Translate(parameter as string ?? string.Empty);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
