using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Sukun.App.ViewModels;
using Sukun.Core;
using Sukun.Core.Localization;

namespace Sukun.App.Views.Pages;

public sealed class ExerciseCard
{
    public required Exercise Exercise { get; init; }
    public string Name => ContentText.ExerciseName(Exercise);
    public string Emoji => Exercise.Emoji;
    public string DurationText => Loc.T("duration.seconds", Exercise.DurationSeconds);
    public string MetaText =>
        $"{Exercise.BodyRegion.DisplayName()} · {Exercise.BreakKind.Title()}" +
        (Exercise.RequiresStanding ? " · " + Loc.T("common.standing") : " · " + Loc.T("common.seated"));
    public string Instructions => ContentText.Instructions(Exercise);
    public string EvidenceTag => Exercise.EvidenceTag;
    public string SafetyCue => ContentText.SafetyCue(Exercise);
    public string PhasePreview => Exercise.Phases.Count == 0
        ? string.Empty
        : string.Join("  ›  ", Exercise.Phases.Take(3).Select(p => ContentText.PhaseHeadline(Exercise, p).ToLowerInvariant()));
}

public partial class ExerciseLibraryPage : UserControl, IDashboardPage
{
    private readonly AppHost _host;
    private readonly MainViewModel _viewModel;
    private readonly List<ExerciseCard> _cards;
    private readonly List<ToggleButton> _filters = new();
    private BodyRegion? _activeRegion;
    private bool _ready;

    public ExerciseLibraryPage(AppHost host, MainViewModel viewModel)
    {
        InitializeComponent();
        _host = host;
        _viewModel = viewModel;

        _cards = ExerciseLibrary.Exercises
            .Prepend(ExerciseLibrary.EyeReset)
            .DistinctBy(e => e.Id)
            .Select(e => new ExerciseCard { Exercise = e })
            .ToList();

        BuildFilters();
        _ready = true;
        ApplyFilter(null);
        Localizer.Instance.LanguageChanged += (_, _) =>
        {
            if (!IsLoaded) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                BuildFilters();
                ApplyFilter(_activeRegion);
            }));
        };
    }

    public void OnNavigatedTo()
    {
        // The library is static data; nothing to refresh.
    }

    private void BuildFilters()
    {
        _filters.Clear();
        FilterPanel.Children.Clear();

        var all = CreateChip(Loc.T("exercises.allRegions"), null);
        _filters.Add(all);
        FilterPanel.Children.Add(all);

        foreach (var region in Enum.GetValues<BodyRegion>())
        {
            if (!_cards.Any(c => c.Exercise.BodyRegion == region)) continue;
            var chip = CreateChip(region.DisplayName(), region);
            _filters.Add(chip);
            FilterPanel.Children.Add(chip);
        }
    }

    private ToggleButton CreateChip(string label, BodyRegion? region)
    {
        var chip = new ToggleButton
        {
            Content = label,
            Tag = region,
            Style = (Style)FindResource("Chip"),
        };
        chip.Checked += (_, _) => ApplyFilter(region);
        return chip;
    }

    private void ApplyFilter(BodyRegion? region)
    {
        if (!_ready) return;
        _activeRegion = region;
        foreach (var chip in _filters)
        {
            var chipRegion = chip.Tag is BodyRegion value ? value : (BodyRegion?)null;
            chip.IsChecked = chipRegion == region;
        }

        var filtered = region is null
            ? _cards
            : _cards.Where(c => c.Exercise.BodyRegion == region).ToList();
        ExerciseList.ItemsSource = filtered;
    }

    private void OnStartExerciseClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ExerciseCard card })
        {
            _host.StartExerciseNow(card.Exercise, Loc.T("reason.library"));
        }
    }
}
