using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sukun.App.Controls;

/// <summary>
/// Two-state HUD shell: a quiet 64 px ambient token and a full card.
/// The compact state deliberately has no dismiss action; dismissal remains
/// explicit in the expanded card so the reminder cannot be lost by accident.
/// </summary>
public partial class HudFrame : UserControl
{
    public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(
        nameof(IsExpanded), typeof(bool), typeof(HudFrame),
        new FrameworkPropertyMetadata(true, OnExpandedChanged));

    public static readonly DependencyProperty ExpandedContentProperty = DependencyProperty.Register(
        nameof(ExpandedContent), typeof(object), typeof(HudFrame));

    public static readonly DependencyProperty CompactGlyphProperty = DependencyProperty.Register(
        nameof(CompactGlyph), typeof(string), typeof(HudFrame), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty CompactLabelProperty = DependencyProperty.Register(
        nameof(CompactLabel), typeof(string), typeof(HudFrame), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty CompactGlyphFontFamilyProperty = DependencyProperty.Register(
        nameof(CompactGlyphFontFamily), typeof(FontFamily), typeof(HudFrame),
        new PropertyMetadata(new FontFamily("Segoe UI Emoji")));

    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(Brush), typeof(HudFrame),
        new PropertyMetadata(Brushes.Goldenrod));

    public static readonly DependencyProperty CompactBackgroundProperty = DependencyProperty.Register(
        nameof(CompactBackground), typeof(Brush), typeof(HudFrame),
        new PropertyMetadata(Brushes.Transparent));

    public static readonly DependencyProperty CompactAutomationNameProperty = DependencyProperty.Register(
        nameof(CompactAutomationName), typeof(string), typeof(HudFrame), new PropertyMetadata(string.Empty));

    public HudFrame()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateState();
    }

    public bool IsExpanded
    {
        get => (bool)GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    public object? ExpandedContent
    {
        get => GetValue(ExpandedContentProperty);
        set => SetValue(ExpandedContentProperty, value);
    }

    public string CompactGlyph
    {
        get => (string)GetValue(CompactGlyphProperty);
        set => SetValue(CompactGlyphProperty, value);
    }

    public string CompactLabel
    {
        get => (string)GetValue(CompactLabelProperty);
        set => SetValue(CompactLabelProperty, value);
    }

    public FontFamily CompactGlyphFontFamily
    {
        get => (FontFamily)GetValue(CompactGlyphFontFamilyProperty);
        set => SetValue(CompactGlyphFontFamilyProperty, value);
    }

    public Brush AccentBrush
    {
        get => (Brush)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    public Brush CompactBackground
    {
        get => (Brush)GetValue(CompactBackgroundProperty);
        set => SetValue(CompactBackgroundProperty, value);
    }

    public string CompactAutomationName
    {
        get => (string)GetValue(CompactAutomationNameProperty);
        set => SetValue(CompactAutomationNameProperty, value);
    }

    public event EventHandler? ExpandedChanged;

    public void Expand() => IsExpanded = true;

    public void Collapse() => IsExpanded = false;

    private static void OnExpandedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var frame = (HudFrame)d;
        frame.UpdateState();
        frame.ExpandedChanged?.Invoke(frame, EventArgs.Empty);
    }

    private void OnAmbientClick(object sender, RoutedEventArgs e)
    {
        IsExpanded = true;
        e.Handled = true;
    }

    private void UpdateState()
    {
        if (ExpandedRoot is null || AmbientRoot is null) return;
        ExpandedRoot.Visibility = IsExpanded ? Visibility.Visible : Visibility.Collapsed;
        AmbientRoot.Visibility = IsExpanded ? Visibility.Collapsed : Visibility.Visible;
    }
}
