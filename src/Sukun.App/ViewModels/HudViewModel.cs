using Sukun.App.UI;
using Sukun.Core;
using Sukun.Core.Localization;

namespace Sukun.App.ViewModels;

public sealed class HudViewModel : ObservableObject
{
    public HudViewModel(BreakRequest request)
    {
        Request = request;
    }

    public BreakRequest Request { get; }

    public string Eyebrow => Request.IsEyeReset
        ? Loc.T("hud.eyebrowEye")
        : Request.Kind == BreakKind.WalkingBreak
            ? Loc.T("hud.eyebrowWalk")
            : Loc.T("hud.eyebrowMicro");

    public string Title => ContentText.ExerciseName(Request.Exercise);
    public string Emoji => Request.Exercise.Emoji;
    public string Reason => Request.Reason;
    public string Cue => ContentText.Instructions(Request.Exercise);
    public string RegionText => Loc.T("hud.regionDuration",
        Request.Exercise.BodyRegion.DisplayName(), Request.Exercise.DurationSeconds);
    public string SafetyCue => ContentText.SafetyCue(Request.Exercise);
    public string StartLabel => Loc.T(Request.IsEyeReset ? "common.doItNow" : "hud.startStretch");
    public bool IsEyeReset => Request.IsEyeReset;
    public string CompactLabel => RegionText.Split('·')[0].Trim();
    public string CompactAutomationName => $"{Eyebrow}, {Title}";
}
