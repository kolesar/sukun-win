using System.Windows;
using Sukun.Core.Localization;

namespace Sukun.App.Views;

public partial class IcsSubscriptionWindow : Window
{
    public IcsSubscriptionWindow()
    {
        InitializeComponent();
    }

    public string SubscriptionName => NameBox.Text.Trim();
    public string SubscriptionUrl => UrlBox.Text.Trim();

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text) || string.IsNullOrWhiteSpace(UrlBox.Text))
        {
            MessageBox.Show(this, Loc.T("dialogs.icsMissing"), Loc.T("dialogs.icsMissingTitle"),
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
