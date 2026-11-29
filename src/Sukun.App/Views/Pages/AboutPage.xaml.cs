using System.Windows.Controls;
using Sukun.App.ViewModels;
using Sukun.Core;
using Sukun.Core.Localization;

namespace Sukun.App.Views.Pages;

public partial class AboutPage : UserControl, IDashboardPage
{
    private readonly AppHost _host;
    private readonly MainViewModel _viewModel;

    public AboutPage(AppHost host, MainViewModel viewModel)
    {
        InitializeComponent();
        _host = host;
        _viewModel = viewModel;
        RefreshFacts();
    }

    private void RefreshFacts()
    {
        FactList.ItemsSource = HealthFactLibrary.Facts
            .Select(fact => new
            {
                Category = ContentText.FactCategory(fact),
                Text = ContentText.FactText(fact),
                Source = fact.Source,
            })
            .ToList();
    }

    public void OnNavigatedTo() => RefreshFacts();
}
