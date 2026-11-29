using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Sukun.App.ViewModels;
using Sukun.Core.Localization;

namespace Sukun.App.Views.Pages;

public partial class InsightsPage : UserControl, IDashboardPage
{
    private readonly AppHost _host;
    private readonly MainViewModel _viewModel;
    private readonly StringBuilder _transcript = new();
    private bool _coachBusy;
    private bool _transcriptStarted;

    public InsightsPage(AppHost host, MainViewModel viewModel)
    {
        InitializeComponent();
        _host = host;
        _viewModel = viewModel;
        UpdateCoachProviderLabel();
    }

    public void OnNavigatedTo()
    {
        _viewModel.Refresh();
        _viewModel.RefreshCollections();
        UpdateCoachProviderLabel();
    }

    private void UpdateCoachProviderLabel()
    {
        var provider = _host.Preferences.CoachProviderId;
        CoachProviderText.Text = provider switch
        {
            "auto" or "automatic" => Loc.T("general.providerAuto"),
            "ollama" => Loc.T("insights.providerOllama"),
            "foundry" => Loc.T("general.providerFoundry"),
            "openai" or "openai-compatible" => Loc.T("insights.providerOpenAI"),
            _ => Loc.T("insights.providerDeterministic"),
        };
    }

    private void OnCoachChipClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string prompt })
        {
            CoachInput.Text = prompt;
            _ = SendCoachAsync(prompt);
        }
    }

    private void OnCoachInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            _ = SendCoachAsync(CoachInput.Text);
        }
    }

    private void OnCoachSendClick(object sender, RoutedEventArgs e) => _ = SendCoachAsync(CoachInput.Text);

    private async Task SendCoachAsync(string question)
    {
        question = question?.Trim() ?? string.Empty;
        if (question.Length == 0 || _coachBusy) return;

        _coachBusy = true;
        CoachSendButton.IsEnabled = false;
        if (!_transcriptStarted)
        {
            _transcript.Clear();
            _transcriptStarted = true;
        }

        _transcript.AppendLine(Loc.T("insights.youLabel", question));
        _transcript.Append(Loc.T("insights.coachLabel"));
        CoachTranscript.Text = _transcript.ToString();

        var assistantStart = _transcript.Length;
        try
        {
            await _host.AskCoachAsync(question, delta =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _transcript.Append(delta);
                    CoachTranscript.Text = _transcript.ToString();
                }));
            });
        }
        catch (Exception ex)
        {
            _transcript.Append(Loc.T("insights.coachError", ex.Message));
        }
        finally
        {
            _transcript.AppendLine().AppendLine();
            CoachTranscript.Text = _transcript.ToString();
            CoachInput.Text = string.Empty;
            _coachBusy = false;
            CoachSendButton.IsEnabled = true;
            _ = assistantStart;
        }
    }
}
