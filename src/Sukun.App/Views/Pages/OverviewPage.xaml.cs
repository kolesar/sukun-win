using System.Windows.Controls;
using Sukun.App.ViewModels;

namespace Sukun.App.Views.Pages;

public partial class OverviewPage : UserControl, IDashboardPage
{
    private readonly AppHost _host;
    private readonly MainViewModel _viewModel;

    public OverviewPage(AppHost host, MainViewModel viewModel)
    {
        InitializeComponent();
        _host = host;
        _viewModel = viewModel;
    }

    public void OnNavigatedTo()
    {
        _viewModel.Refresh();
        _viewModel.RefreshCollections();
        _viewModel.RefreshPrayerRows();
    }
}
