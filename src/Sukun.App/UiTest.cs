using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Sukun.App.Localization;
using Sukun.App.Services;
using Sukun.App.ViewModels;
using Sukun.App.Views;
using Sukun.App.Views.Pages;
using Sukun.Core;
using Sukun.Core.Localization;
using Sukun.Core.Prayer;

namespace Sukun.App;

public static class UiTest
{
	[Serializable]
	[CompilerGenerated]
	private sealed class CompilerCache
	{
		public static readonly CompilerCache CacheInstance = new CompilerCache();

		public static Func<ValueTuple<string, bool, string>, bool> Delegate_9_0;

		public static Func<OnboardingWindow, bool> Delegate_10_0;

		public static Action Delegate_11_0;

		public static Action Delegate_11_1;

		public static Action Delegate_11_2;

		public static Action Delegate_11_3;

		public static Action Delegate_11_4;

		public static Action Delegate_11_5;

		public static Action Delegate_11_6;

		public static Action Delegate_11_7;

		public static Action Delegate_11_8;

		public static Action Delegate_12_0;

		public static Action Delegate_12_1;

		public static Action Delegate_13_0;

		public static Action Delegate_13_1;

		public static Action Delegate_13_2;

		public static Action Delegate_13_3;

		public static Func<ScrollViewer, double> Delegate_14_5;

		public static Action Delegate_14_0;

		public static Action Delegate_14_1;

		public static Func<HudWindow, bool> Delegate_14_6;

		public static Action Delegate_14_2;

		public static Action Delegate_14_3;

		public static Func<PrayerHudWindow, bool> Delegate_14_7;

		public static Action Delegate_14_4;

		public static Func<ToggleButton, bool> Delegate_15_3;

		public static Action Delegate_15_0;

		public static Func<ToggleButton, bool> Delegate_15_4;

		public static Action Delegate_15_1;

		public static Func<Button, bool> Delegate_15_5;

		public static Action Delegate_15_2;

		public static Action Delegate_16_0;

		public static Action Delegate_16_1;

		public static Func<Window?> Delegate_16_4;

		public static Action Delegate_16_2;

		public static Func<Window?> Delegate_17_3;

		public static Action Delegate_17_0;

		public static Action Delegate_17_1;

		public static Func<object, bool> Delegate_18_6;

		public static Action Delegate_18_0;

		public static Action Delegate_18_1;

		public static Action Delegate_18_2;

		public static Action Delegate_18_3;

		public static Action Delegate_18_4;

		public static Action Delegate_18_5;

		public static Func<char, bool> Delegate_19_0;

		public static Action Delegate_20_0;

		public static Func<NavItem, string> Delegate_21_1;

		public static Action Delegate_21_0;

		public static Action Delegate_22_0;

		public static Func<PopoverWindow, bool> Delegate_22_2;

		public static Action Delegate_22_1;

		public static Func<char, char> Delegate_41_0;

		internal bool Run_Delegate_90(ValueTuple<string, bool, string> r)
		{
			//IL_0000: Unknown result type (might be due to invalid IL or missing references)
			return r.Item2;
		}

		internal bool RunOnboardingScenario_Delegate_100(OnboardingWindow w)
		{
			return ((UIElement)w).IsVisible;
		}

		internal void RunPopoverScenario_Delegate_110()
		{
			_host.Engine.Tick(new SignalSnapshot
			{
				Now = global::System.DateTime.Now,
				HidIdleSeconds = 1.0,
				ScheduleInsight = _host.Schedule
			});
			Assert.Equal(ActivityState.OffDuty, _host.Engine.Mode.State);
			OffDutyReason offDuty = _host.Engine.Mode.OffDuty;
			bool condition = (uint)(offDuty - 1) <= 1u;
			Assert.True(condition, $"expected an off-schedule reason but was {_host.Engine.Mode.OffDuty}");
			_viewModel.Refresh();
			Assert.Equal("—", _viewModel.Countdown);
		}

		internal void RunPopoverScenario_Delegate_111()
		{
			//IL_009e: Unknown result type (might be due to invalid IL or missing references)
			_host.Preferences.RespectWorkHours = false;
			_host.Preferences.WeekdaysOnly = false;
			_host.ApplyPreferences(_host.Preferences);
			_host.Engine.Tick(new SignalSnapshot
			{
				Now = global::System.DateTime.Now,
				HidIdleSeconds = 1.0,
				ScheduleInsight = _host.Schedule,
				FrontmostAppCategory = WorkAppCategory.CodingAndWriting
			});
			Assert.Equal(ActivityState.Working, _host.Engine.Mode.State);
			SimulateActiveDesk(TimeSpan.FromMinutes(9.0));
			_viewModel.Refresh();
			Assert.True(Regex.IsMatch(_viewModel.Countdown, "^\\d{2}:\\d{2}$"), "countdown should be mm:ss but was '" + _viewModel.Countdown + "'");
		}

		internal void RunPopoverScenario_Delegate_112()
		{
			_popover = new PopoverWindow(_viewModel, _manager);
			((Window)_popover).WindowStartupLocation = (WindowStartupLocation)0;
			((Window)_popover).Left = 1300.0;
			((Window)_popover).Top = 120.0;
			((Window)_popover).Show();
			_viewModel.Refresh();
			Pump();
			Assert.True(((UIElement)_popover).IsVisible, "popover should be visible");
			string countdown = _viewModel.Countdown;
			Assert.True(Regex.IsMatch(countdown, "^\\d{2}:\\d{2}$"), "countdown should be mm:ss but was '" + countdown + "'");
			Assert.NotNull(FindTextBlock((DependencyObject?)(object)_popover, countdown), "countdown should be visible in the popover");
			Shot((FrameworkElement)(object)_popover, "popover-live");
		}

		internal void RunPopoverScenario_Delegate_113()
		{
			//IL_0018: Unknown result type (might be due to invalid IL or missing references)
			Button? button = UiTest.ByAutomationName<Button>((DependencyObject?)(object)_popover, "Pause or resume reminders") ?? throw new InvalidOperationException("pause button missing");
			Click(button);
			Pump();
			_viewModel.Refresh();
			Assert.True(_host.IsPaused, "manual pause should be active");
			Assert.Contains(_viewModel.PauseText, "Paused until");
			Shot((FrameworkElement)(object)_popover, "popover-paused");
			Click(button);
			Pump();
			Assert.False(_host.IsPaused, "resume should clear the pause");
		}

		internal void RunPopoverScenario_Delegate_114()
		{
			//IL_004f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0054: Unknown result type (might be due to invalid IL or missing references)
			//IL_0018: Unknown result type (might be due to invalid IL or missing references)
			Click(ById<Button>((DependencyObject?)(object)_popover, "Snooze15Button") ?? throw new InvalidOperationException("snooze missing"));
			global::System.DateTime? snoozedUntil = _host.Engine.SnoozedUntil;
			Assert.NotNull(snoozedUntil);
			TimeSpan val = snoozedUntil.Value - global::System.DateTime.Now;
			double totalMinutes = val.TotalMinutes;
			Assert.True(totalMinutes > 13.0 && totalMinutes < 16.0, $"expected ~15 minutes, got {totalMinutes:0.0}");
		}

		internal void RunPopoverScenario_Delegate_115()
		{
			Click(UiTest.ById<Button>((DependencyObject?)(object)_popover, "TakeBreakButton"));
			Pump();
			OverlayWindow overlayWindow = Enumerable.FirstOrDefault<OverlayWindow>(Enumerable.OfType<OverlayWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
			Assert.NotNull(overlayWindow);
			Assert.True(((UIElement)overlayWindow).IsVisible, "overlay should be visible");
			Shot((FrameworkElement)(object)overlayWindow, "overlay-running");
		}

		internal void RunPopoverScenario_Delegate_116()
		{
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			OverlayWindow overlayWindow = Enumerable.First<OverlayWindow>(Enumerable.OfType<OverlayWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)overlayWindow, "Pause") ?? throw new InvalidOperationException("pause missing"));
			Pump();
			Assert.True(UiTest.ByContent<Button>((DependencyObject?)(object)overlayWindow, "Resume") != null, "button should read Resume");
			Shot((FrameworkElement)(object)overlayWindow, "overlay-paused");
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)overlayWindow, "Resume"));
			Pump();
			Assert.True(UiTest.ByContent<Button>((DependencyObject?)(object)overlayWindow, "Pause") != null, "button should read Pause again");
		}

		internal void RunPopoverScenario_Delegate_117()
		{
			OverlayWindow root = Enumerable.First<OverlayWindow>(Enumerable.OfType<OverlayWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
			int breaksSkipped = _host.Stats.BreaksSkipped;
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)root, "Skip break"));
			Pump();
			Assert.False(_host.OverlayVisible, "overlay state should clear");
			Assert.True(_host.Stats.BreaksSkipped > breaksSkipped, "skip should be recorded");
		}

		internal void RunPopoverScenario_Delegate_118()
		{
			Click(UiTest.ById<Button>((DependencyObject?)(object)_popover, "OpenDashboardButton"));
			Pump();
			_dashboard = Enumerable.FirstOrDefault<DashboardWindow>(Enumerable.OfType<DashboardWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
			Assert.NotNull(_dashboard);
			Assert.True(((UIElement)_dashboard).IsVisible, "dashboard should be visible");
			Assert.Equal("Overview", _dashboard.PageTitleText.Text);
			Shot((FrameworkElement)(object)_dashboard, "dashboard-overview");
		}

		internal void RunDashboardScenario_Delegate_120()
		{
			//IL_0018: Unknown result type (might be due to invalid IL or missing references)
			//IL_001d: Unknown result type (might be due to invalid IL or missing references)
			//IL_002e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0033: Unknown result type (might be due to invalid IL or missing references)
			//IL_0044: Unknown result type (might be due to invalid IL or missing references)
			//IL_0049: Unknown result type (might be due to invalid IL or missing references)
			//IL_005a: Unknown result type (might be due to invalid IL or missing references)
			//IL_005f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0070: Unknown result type (might be due to invalid IL or missing references)
			//IL_0075: Unknown result type (might be due to invalid IL or missing references)
			//IL_0086: Unknown result type (might be due to invalid IL or missing references)
			//IL_008b: Unknown result type (might be due to invalid IL or missing references)
			//IL_009c: Unknown result type (might be due to invalid IL or missing references)
			//IL_00a1: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
			//IL_00bb: Unknown result type (might be due to invalid IL or missing references)
			//IL_00be: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ca: Unknown result type (might be due to invalid IL or missing references)
			DashboardWindow dashboard = _dashboard;
			ValueTuple<string, string>[] array = new ValueTuple<string, string>[7]
			{
				new ValueTuple<string, string>("Insights", "Insights"),
				new ValueTuple<string, string>("Exercises", "Exercise Library"),
				new ValueTuple<string, string>("Prayer First", "Prayer First"),
				new ValueTuple<string, string>("Sound & Pacing", "Sound & Pacing"),
				new ValueTuple<string, string>("Calendars", "Calendars & Sensors"),
				new ValueTuple<string, string>("General", "General"),
				new ValueTuple<string, string>("About", "About Sukun")
			};
			for (int i = 0; i < array.Length; i++)
			{
				DisplayClass12_0 Locals3 = new DisplayClass12_0();
				ValueTuple<string, string> val = array[i];
				Locals3.navLabel = val.Item1;
				string item = val.Item2;
				NavItem selectedItem = Enumerable.First<NavItem>(Enumerable.OfType<NavItem>((global::System.Collections.IEnumerable)((ItemsControl)dashboard.NavList).Items), (Func<NavItem, bool>)((NavItem navItem) => navItem.Title == Locals3.navLabel));
				((Selector)dashboard.NavList).SelectedItem = selectedItem;
				Pump();
				Assert.Equal(item, dashboard.PageTitleText.Text);
				Assert.NotNull(dashboard.PageHost.Content);
				Shot((FrameworkElement)(object)dashboard, "dashboard-" + Slug(Locals3.navLabel));
			}
			((Selector)dashboard.NavList).SelectedIndex = 0;
			Pump();
		}

		internal void RunDashboardScenario_Delegate_121()
		{
			DashboardWindow? dashboard = _dashboard;
			Assert.True(ThemeService.IsDark, "harness starts dark");
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)dashboard, "Toggle theme"));
			Pump();
			Assert.False(ThemeService.IsDark, "theme should be light");
			Assert.Equal("light", _host.Preferences.AppTheme, "explicit theme choice should persist");
			Shot((FrameworkElement)(object)dashboard, "dashboard-overview-light");
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)dashboard, "Toggle theme"));
			Pump();
			Assert.True(ThemeService.IsDark, "theme should return to dark");
			Assert.Equal("dark", _host.Preferences.AppTheme, "dark choice should persist");
		}

		internal void RunGeneralScenario_Delegate_130()
		{
			Navigate("General");
			GeneralPage generalPage = (GeneralPage)_dashboard.PageHost.Content;
			Pump();
			Assert.True(generalPage.EnabledSwitch.IsChecked == true, "reminders should be enabled");
			Assert.Equal(25.0, ((RangeBase)generalPage.IntervalSlider).Value);
			Assert.Equal(90.0, ((RangeBase)generalPage.SittingCapSlider).Value);
			Assert.Contains(generalPage.IntervalLabel.Text, "25");
		}

		internal void RunGeneralScenario_Delegate_131()
		{
			Navigate("General");
			GeneralPage obj = (GeneralPage)_dashboard.PageHost.Content;
			SetToggle(obj.EnabledSwitch, on: false);
			Pump();
			_host.Engine.Tick(new SignalSnapshot
			{
				Now = global::System.DateTime.Now,
				HidIdleSeconds = 1.0,
				ScheduleInsight = _host.Schedule
			});
			Assert.False(_host.Preferences.IsEnabled, "preference should be false");
			Assert.Equal(OffDutyReason.PausedByUser, _host.Engine.Mode.OffDuty);
			Shot((FrameworkElement)(object)_dashboard, "general-disabled");
			SetToggle(obj.EnabledSwitch, on: true);
			Pump();
			Assert.True(_host.Preferences.IsEnabled, "reminders should be enabled again");
		}

		internal void RunGeneralScenario_Delegate_132()
		{
			Navigate("General");
			GeneralPage obj = (GeneralPage)_dashboard.PageHost.Content;
			SetRange(obj.IntervalSlider, 45.0);
			Pump();
			Assert.Equal(45, _host.Preferences.MicroBreakIntervalMinutes);
			Assert.Contains(obj.IntervalLabel.Text, "45");
			Shot((FrameworkElement)(object)_dashboard, "general-interval-45");
			SetRange(obj.IntervalSlider, 25.0);
		}

		internal void RunGeneralScenario_Delegate_133()
		{
			Navigate("General");
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)_dashboard, "Replay the welcome tour"));
			Pump();
			OnboardingWindow onboardingWindow = Enumerable.FirstOrDefault<OnboardingWindow>(Enumerable.OfType<OnboardingWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
			Assert.NotNull(onboardingWindow);
			Assert.True(((UIElement)onboardingWindow).IsVisible, "onboarding should reopen");
			Shot((FrameworkElement)(object)onboardingWindow, "general-replay-onboarding");
			((Window)onboardingWindow).Close();
			_host.Preferences.HasCompletedOnboarding = true;
			_host.Save();
			Pump();
		}

		internal void RunSoundAndHudScenario_Delegate_140()
		{
			Navigate("Sound & Pacing");
			ScrollViewer obj = Enumerable.FirstOrDefault<ScrollViewer>((global::System.Collections.Generic.IEnumerable<ScrollViewer>)Enumerable.OrderByDescending<ScrollViewer, double>(UiTest.FindDescendants<ScrollViewer>((DependencyObject)(object)_dashboard), (Func<ScrollViewer, double>)((ScrollViewer s) => ((FrameworkElement)s).ActualWidth)));
			if (obj != null)
			{
				obj.ScrollToEnd();
			}
			Pump();
			Shot((FrameworkElement)(object)_dashboard, "sound-live-previews");
			object content = _dashboard.PageHost.Content;
			Click(UiTest.ById<Button>((DependencyObject?)((content is DependencyObject) ? content : null), "PreviewStretchHud"));
			Pump();
			HudWindow hudWindow = Enumerable.FirstOrDefault<HudWindow>(Enumerable.OfType<HudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
			Assert.NotNull(hudWindow);
			Assert.True(((UIElement)hudWindow).IsVisible, "HUD should be visible");
			Assert.True(UiTest.ByContent<Button>((DependencyObject?)(object)hudWindow, "Start stretch") != null, "HUD should offer Start now");
			Shot((FrameworkElement)(object)hudWindow, "hud-stretch-preview");
			Click(UiTest.ById<Button>((DependencyObject)(object)hudWindow, "HudCollapse"));
			Pump();
			Assert.NotNull(UiTest.ById<Button>((DependencyObject)(object)hudWindow, "HudCompact"), "collapsed HUD should expose an ambient token");
			Shot((FrameworkElement)(object)hudWindow, "hud-stretch-collapsed");
			Click(UiTest.ById<Button>((DependencyObject)(object)hudWindow, "HudCompact"));
			Pump();
			Assert.True(UiTest.ByContent<Button>((DependencyObject?)(object)hudWindow, "Start stretch") != null, "expanded HUD should restore actions");
		}

		internal double RunSoundAndHudScenario_Delegate_145(ScrollViewer s)
		{
			return ((FrameworkElement)s).ActualWidth;
		}

		internal void RunSoundAndHudScenario_Delegate_141()
		{
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)Enumerable.First<HudWindow>(Enumerable.OfType<HudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows)), "Start stretch"));
			Pump();
			OverlayWindow overlayWindow = Enumerable.FirstOrDefault<OverlayWindow>(Enumerable.OfType<OverlayWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
			Assert.NotNull(overlayWindow);
			Assert.True(((UIElement)overlayWindow).IsVisible, "overlay should open from the HUD");
			Shot((FrameworkElement)(object)overlayWindow, "overlay-from-hud");
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)overlayWindow, "Skip break"));
			Pump();
		}

		internal void RunSoundAndHudScenario_Delegate_142()
		{
			Navigate("Sound & Pacing");
			object content = _dashboard.PageHost.Content;
			Click(UiTest.ById<Button>((DependencyObject?)((content is DependencyObject) ? content : null), "PreviewStretchHud"));
			Pump();
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)Enumerable.First<HudWindow>(Enumerable.OfType<HudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows)), "Remind me in 5 min"));
			Wait(400);
			Assert.False(Enumerable.Any<HudWindow>(Enumerable.OfType<HudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows), (Func<HudWindow, bool>)((HudWindow w) => ((UIElement)w).IsVisible)), "HUD should be gone after snoozing");
		}

		internal bool RunSoundAndHudScenario_Delegate_146(HudWindow w)
		{
			return ((UIElement)w).IsVisible;
		}

		internal void RunSoundAndHudScenario_Delegate_143()
		{
			Navigate("Sound & Pacing");
			object content = _dashboard.PageHost.Content;
			Click(UiTest.ById<Button>((DependencyObject?)((content is DependencyObject) ? content : null), "PreviewEyeHud"));
			Pump();
			HudWindow hudWindow = Enumerable.First<HudWindow>(Enumerable.OfType<HudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
			Assert.True(((UIElement)hudWindow).IsVisible);
			Assert.NotNull(FindTextBlock((DependencyObject?)(object)hudWindow, "20-20-20 Eye Reset"));
			Assert.True(UiTest.ByContent<Button>((DependencyObject?)(object)hudWindow, "Do it now") != null, "eye HUD should say Do it now");
			Shot((FrameworkElement)(object)hudWindow, "hud-eye-preview");
			Click(UiTest.ByAutomationName<Button>((DependencyObject?)(object)hudWindow, "Dismiss reminder"));
			Pump();
		}

		internal void RunSoundAndHudScenario_Delegate_144()
		{
			Navigate("Sound & Pacing");
			object content = _dashboard.PageHost.Content;
			Click(UiTest.ById<Button>((DependencyObject?)((content is DependencyObject) ? content : null), "PreviewPrayerHud"));
			Pump();
			PrayerHudWindow prayerHudWindow = Enumerable.First<PrayerHudWindow>(Enumerable.OfType<PrayerHudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
			Assert.True(((UIElement)prayerHudWindow).IsVisible);
			int count = ((global::System.Collections.Generic.IReadOnlyCollection<PrayerName>)_host.PrayerEngine.CompletedPrayersToday).Count;
			Shot((FrameworkElement)(object)prayerHudWindow, "hud-prayer-preview");
			Click(UiTest.ById<Button>((DependencyObject)(object)prayerHudWindow, "HudCollapse"));
			Pump();
			Assert.NotNull(UiTest.ById<Button>((DependencyObject)(object)prayerHudWindow, "HudCompact"), "collapsed prayer HUD should expose an ambient token");
			Shot((FrameworkElement)(object)prayerHudWindow, "hud-prayer-collapsed");
			Click(UiTest.ById<Button>((DependencyObject)(object)prayerHudWindow, "HudCompact"));
			Pump();
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)prayerHudWindow, "Mark as prayed"));
			Wait(400);
			Assert.True(((global::System.Collections.Generic.IReadOnlyCollection<PrayerName>)_host.PrayerEngine.CompletedPrayersToday).Count > count, "marking a prayer should record completion");
			Assert.False(Enumerable.Any<PrayerHudWindow>(Enumerable.OfType<PrayerHudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows), (Func<PrayerHudWindow, bool>)((PrayerHudWindow w) => ((UIElement)w).IsVisible)), "prayer HUD should close after marking");
		}

		internal bool RunSoundAndHudScenario_Delegate_147(PrayerHudWindow w)
		{
			return ((UIElement)w).IsVisible;
		}

		internal void RunExerciseScenario_Delegate_150()
		{
			Navigate("Exercises");
			ExerciseLibraryPage obj = (ExerciseLibraryPage)_dashboard.PageHost.Content;
			ClickToggle(Enumerable.First<ToggleButton>(UiTest.FindDescendants<ToggleButton>((DependencyObject)(object)obj), (Func<ToggleButton, bool>)((ToggleButton t) => ((ContentControl)t).Content?.ToString() == "Neck")));
			Pump();
			global::System.Collections.IEnumerable itemsSource = obj.ExerciseList.ItemsSource;
			int actual = ((itemsSource != null) ? Enumerable.Count<object>(Enumerable.Cast<object>(itemsSource)) : 0);
			Assert.Equal(2, actual);
			Shot((FrameworkElement)(object)obj, "exercises-neck");
		}

		internal bool RunExerciseScenario_Delegate_153(ToggleButton t)
		{
			return ((ContentControl)t).Content?.ToString() == "Neck";
		}

		internal void RunExerciseScenario_Delegate_151()
		{
			ExerciseLibraryPage exerciseLibraryPage = (ExerciseLibraryPage)_dashboard.PageHost.Content;
			ClickToggle(Enumerable.First<ToggleButton>(UiTest.FindDescendants<ToggleButton>((DependencyObject)(object)exerciseLibraryPage), (Func<ToggleButton, bool>)((ToggleButton t) => ((ContentControl)t).Content?.ToString() == "All regions")));
			Pump();
			global::System.Collections.IEnumerable itemsSource = exerciseLibraryPage.ExerciseList.ItemsSource;
			Assert.Equal(13, (itemsSource != null) ? Enumerable.Count<object>(Enumerable.Cast<object>(itemsSource)) : 0);
		}

		internal bool RunExerciseScenario_Delegate_154(ToggleButton t)
		{
			return ((ContentControl)t).Content?.ToString() == "All regions";
		}

		internal void RunExerciseScenario_Delegate_152()
		{
			Click(Enumerable.First<Button>(UiTest.FindDescendants<Button>((DependencyObject)(object)(ExerciseLibraryPage)_dashboard.PageHost.Content), (Func<Button, bool>)((Button b) => (((ContentControl)b).Content?.ToString() ?? "") == "Start now")));
			Pump();
			OverlayWindow overlayWindow = Enumerable.FirstOrDefault<OverlayWindow>(Enumerable.OfType<OverlayWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
			Assert.NotNull(overlayWindow);
			Shot((FrameworkElement)(object)overlayWindow, "overlay-from-library");
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)overlayWindow, "Skip break"));
			Pump();
		}

		internal bool RunExerciseScenario_Delegate_155(Button b)
		{
			return (((ContentControl)b).Content?.ToString() ?? "") == "Start now";
		}

		internal void RunPrayerScenario_Delegate_160()
		{
			Navigate("Prayer First");
			PrayerPage obj = (PrayerPage)_dashboard.PageHost.Content;
			Pump();
			Assert.Equal(5, ((Collection<PrayerRowViewModel>)(object)_viewModel.PrayerRows).Count);
			Assert.True(obj.PrayerSwitch.IsChecked == true, "prayer should be enabled from onboarding");
			Shot((FrameworkElement)(object)_dashboard, "prayer-configured");
		}

		internal void RunPrayerScenario_Delegate_161()
		{
			Navigate("Prayer First");
			PrayerPage obj = (PrayerPage)_dashboard.PageHost.Content;
			((Selector)obj.SourceBox).SelectedIndex = 2;
			Pump();
			Assert.Equal(PrayerScheduleSource.AlAdhan, _host.Preferences.Prayer.Source);
			((Selector)obj.SourceBox).SelectedIndex = 3;
			Pump();
			Assert.Equal(PrayerScheduleSource.OfflineAstronomical, _host.Preferences.Prayer.Source);
		}

		internal void RunPrayerScenario_Delegate_162()
		{
			//IL_0038: Unknown result type (might be due to invalid IL or missing references)
			//IL_006d: Expected O, but got Unknown
			DisplayClass16_0 Locals5 = new DisplayClass16_0();
			Navigate("Prayer First");
			Locals5.page = (PrayerPage)_dashboard.PageHost.Content;
			Locals5.dialog = null;
			RunModal((Action)delegate
			{
				Click(UiTest.ByContent<Button>((DependencyObject?)(object)Locals5.page, "Find…"));
			}, () => (Window?)(object)Enumerable.FirstOrDefault<LocationSearchWindow>(Enumerable.OfType<LocationSearchWindow>((global::System.Collections.IEnumerable)Application.Current.Windows)), delegate(Window w)
			{
				Locals5.dialog = w;
				LocationSearchWindow obj = (LocationSearchWindow)(object)w;
				Assert.NotNull(obj.QueryBox);
				Shot((FrameworkElement)(object)obj, "prayer-location-search");
				((Window)obj).Close();
			});
			Assert.NotNull(Locals5.dialog, "location dialog should have opened");
			Pump();
		}

		internal Window? RunPrayerScenario_Delegate_164()
		{
			return (Window?)(object)Enumerable.FirstOrDefault<LocationSearchWindow>(Enumerable.OfType<LocationSearchWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
		}

		internal void RunCalendarScenario_Delegate_170()
		{
			//IL_0038: Unknown result type (might be due to invalid IL or missing references)
			//IL_006d: Expected O, but got Unknown
			//IL_00a6: Unknown result type (might be due to invalid IL or missing references)
			DisplayClass17_0 Locals5 = new DisplayClass17_0();
			Navigate("Calendars");
			Locals5.page = (CalendarsPage)_dashboard.PageHost.Content;
			Locals5.dialog = null;
			RunModal((Action)delegate
			{
				Click(UiTest.ByContent<Button>((DependencyObject?)(object)Locals5.page, "Add ICS subscription…"));
			}, () => (Window?)(object)Enumerable.FirstOrDefault<IcsSubscriptionWindow>(Enumerable.OfType<IcsSubscriptionWindow>((global::System.Collections.IEnumerable)Application.Current.Windows)), delegate(Window w)
			{
				Locals5.dialog = w;
				IcsSubscriptionWindow obj = (IcsSubscriptionWindow)(object)w;
				obj.NameBox.Text = "Team calendar";
				obj.UrlBox.Text = "https://example.com/team.ics";
				Shot((FrameworkElement)(object)obj, "calendars-ics-dialog");
				Click(UiTest.ByContent<Button>((DependencyObject?)(object)obj, "Add subscription"));
			});
			Pump();
			global::System.Collections.Generic.IReadOnlyList<ValueTuple<string, string>> readOnlyList = _host.Integrations?.Subscriptions ?? global::System.Array.Empty<ValueTuple<string, string>>();
			Assert.Equal(1, ((global::System.Collections.Generic.IReadOnlyCollection<ValueTuple<string, string>>)readOnlyList).Count);
			Assert.Equal("Team calendar", readOnlyList[0].Item1);
			Pump();
			Assert.Equal(1, ((CollectionView)Locals5.page.SubscriptionList.Items).Count);
			Shot((FrameworkElement)(object)_dashboard, "calendars-with-subscription");
		}

		internal Window? RunCalendarScenario_Delegate_173()
		{
			return (Window?)(object)Enumerable.FirstOrDefault<IcsSubscriptionWindow>(Enumerable.OfType<IcsSubscriptionWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
		}

		internal void RunCalendarScenario_Delegate_171()
		{
			Navigate("Calendars");
			CalendarsPage obj = (CalendarsPage)_dashboard.PageHost.Content;
			SetToggle(obj.GraphSwitch, on: true);
			Pump();
			Assert.True(_host.Preferences.UseMicrosoft365, "M365 preference should be on");
			SetToggle(obj.GraphSwitch, on: false);
			Pump();
			Assert.False(_host.Preferences.UseMicrosoft365, "M365 preference should be off");
		}

		internal void RunLanguageScenario_Delegate_180()
		{
			Navigate("General");
			GeneralPage obj = (GeneralPage)_dashboard.PageHost.Content;
			object selectedItem = Enumerable.First<object>((global::System.Collections.Generic.IEnumerable<object>)Enumerable.ToList<object>(Enumerable.Cast<object>(((ItemsControl)obj.LanguageBox).ItemsSource)), (Func<object, bool>)delegate(object item)
			{
				PropertyInfo property = item.GetType().GetProperty("Code");
				return ((property != null) ? property.GetValue(item) : null) as string == "bs";
			});
			((Selector)obj.LanguageBox).SelectedItem = selectedItem;
			Pump();
			Assert.Equal("bs", _host.Preferences.AppLanguage);
			Assert.Contains(_dashboard.PageTitleText.Text, "Općenito");
			Shot((FrameworkElement)(object)_dashboard, "language-picker-bosnian");
		}

		internal bool RunLanguageScenario_Delegate_186(object item)
		{
			PropertyInfo property = item.GetType().GetProperty("Code");
			return ((property != null) ? property.GetValue(item) : null) as string == "bs";
		}

		internal void RunLanguageScenario_Delegate_181()
		{
			//IL_0099: Unknown result type (might be due to invalid IL or missing references)
			_host.SetLanguage("bs");
			Pump();
			_dashboard.Navigate("overview");
			Pump();
			Assert.Equal("bs", Loc.Current.Code);
			Assert.Equal(Loc.T("nav.overview"), _dashboard.PageTitleText.Text);
			Assert.True(Enumerable.First<NavItem>(Enumerable.OfType<NavItem>((global::System.Collections.IEnumerable)((ItemsControl)_dashboard.NavList).Items)).Title != "Overview", "navigation should be translated");
			Assert.Equal<FlowDirection>((FlowDirection)0, ((FrameworkElement)_dashboard).FlowDirection);
			Shot((FrameworkElement)(object)_dashboard, "language-bosnian");
		}

		internal void RunLanguageScenario_Delegate_182()
		{
			//IL_002e: Unknown result type (might be due to invalid IL or missing references)
			_host.SetLanguage("ar");
			Pump();
			_dashboard.Navigate("overview");
			Pump();
			Assert.Equal<FlowDirection>((FlowDirection)1, ((FrameworkElement)_dashboard).FlowDirection);
			Assert.True(ContainsArabic(Loc.T("nav.overview")), "Arabic catalog should be active");
			Shot((FrameworkElement)(object)_dashboard, "language-arabic-rtl");
		}

		internal void RunLanguageScenario_Delegate_183()
		{
			//IL_002e: Unknown result type (might be due to invalid IL or missing references)
			_host.SetLanguage("ur");
			Pump();
			_dashboard.Navigate("overview");
			Pump();
			Assert.Equal<FlowDirection>((FlowDirection)1, ((FrameworkElement)_dashboard).FlowDirection);
			Assert.True(ContainsArabic(Loc.T("nav.overview")), "Urdu catalog should be active");
			Shot((FrameworkElement)(object)_dashboard, "language-urdu-rtl");
		}

		internal void RunLanguageScenario_Delegate_184()
		{
			//IL_002e: Unknown result type (might be due to invalid IL or missing references)
			_host.SetLanguage("de");
			Pump();
			_dashboard.Navigate("overview");
			Pump();
			Assert.Equal<FlowDirection>((FlowDirection)0, ((FrameworkElement)_dashboard).FlowDirection);
			Assert.Equal("de", _host.Preferences.AppLanguage);
			_host.Save();
			_store.Flush();
			PersistenceStore persistenceStore = new PersistenceStore(_host.Store.DirectoryPath);
			Assert.Equal("de", persistenceStore.State.Preferences.AppLanguage);
			persistenceStore.Dispose();
			Shot((FrameworkElement)(object)_dashboard, "language-german");
		}

		internal void RunLanguageScenario_Delegate_185()
		{
			//IL_002e: Unknown result type (might be due to invalid IL or missing references)
			_host.SetLanguage("en");
			Pump();
			_dashboard.Navigate("overview");
			Pump();
			Assert.Equal<FlowDirection>((FlowDirection)0, ((FrameworkElement)_dashboard).FlowDirection);
			Assert.Equal("Overview", _dashboard.PageTitleText.Text);
			Shot((FrameworkElement)(object)_dashboard, "language-english-restored");
		}

		internal bool ContainsArabic_Delegate_190(char c)
		{
			if (c >= 'ݐ')
			{
				if (c >= 'ﭐ')
				{
					if (c <= '﷿')
					{
						goto IL_0034;
					}
				}
				else if (c <= 'ݿ')
				{
					goto IL_0034;
				}
			}
			else if (c >= '\u0600' && c <= 'ۿ')
			{
				goto IL_0034;
			}
			return false;
			IL_0034:
			return true;
		}

		internal void RunPersistenceScenario_Delegate_200()
		{
			_host.Save();
			_store.Flush();
			PersistenceStore persistenceStore = new PersistenceStore(_host.Store.DirectoryPath);
			Assert.True(persistenceStore.State.Preferences.HasCompletedOnboarding, "onboarding flag should persist");
			Assert.Equal(25, persistenceStore.State.Preferences.MicroBreakIntervalMinutes);
			Assert.Equal(90, persistenceStore.State.Preferences.MaxContinuousSittingMinutes);
			Assert.Equal(PrayerScheduleSource.OfflineAstronomical, persistenceStore.State.Preferences.Prayer.Source);
			Assert.Equal(1, persistenceStore.State.Integrations.IcsSubscriptions.Count);
			Assert.Equal("Team calendar", persistenceStore.State.Integrations.IcsSubscriptions[0].Name);
			persistenceStore.Dispose();
		}

		internal void RunAccessibilityScenario_Delegate_210()
		{
			Assert.NotNull(UiTest.ByAutomationName<Button>((DependencyObject?)(object)_popover, "Pause or resume reminders"));
			Assert.NotNull(UiTest.ByAutomationName<Button>((DependencyObject?)(object)_popover, "Open settings and dashboard"));
			Assert.NotNull(UiTest.ByAutomationName<Button>((DependencyObject?)(object)_popover, "Close popover"));
			Assert.True(((CollectionView)((ItemsControl)_dashboard.NavList).Items).Count == 8, "sidebar should expose eight destinations");
			List<string> val = Enumerable.ToList<string>(Enumerable.Select<NavItem, string>(Enumerable.OfType<NavItem>((global::System.Collections.IEnumerable)((ItemsControl)_dashboard.NavList).Items), (Func<NavItem, string>)((NavItem i) => i.Title)));
			Assert.Contains(string.Join(",", (global::System.Collections.Generic.IEnumerable<string>)val), "Prayer First");
		}

		internal string RunAccessibilityScenario_Delegate_211(NavItem i)
		{
			return i.Title;
		}

		internal void RunTrayScenario_Delegate_220()
		{
			_manager.Initialize();
			Pump();
			Assert.True(condition: true);
		}

		internal void RunTrayScenario_Delegate_221()
		{
			_manager.ShowPopover();
			Pump();
			Assert.True(_manager.IsPopoverVisible, "popover should show through the tray action");
			Assert.True(Enumerable.Any<PopoverWindow>(Enumerable.OfType<PopoverWindow>((global::System.Collections.IEnumerable)Application.Current.Windows), (Func<PopoverWindow, bool>)((PopoverWindow w) => ((UIElement)w).IsVisible)), "a popover window should be visible");
			_manager.HidePopover();
			Pump();
			Assert.False(_manager.IsPopoverVisible, "popover should hide");
		}

		internal bool RunTrayScenario_Delegate_222(PopoverWindow w)
		{
			return ((UIElement)w).IsVisible;
		}

		internal char Slug_Delegate_410(char c)
		{
			if (!char.IsLetterOrDigit(c))
			{
				return '-';
			}
			return c;
		}
	}

	[CompilerGenerated]
	private sealed class DisplayClass12_0
	{
		public string navLabel;

		internal bool RunDashboardScenario_Delegate_2(NavItem i)
		{
			return i.Title == navLabel;
		}
	}

	[CompilerGenerated]
	private sealed class DisplayClass16_0
	{
		public PrayerPage page;

		public Window dialog;

		internal void RunPrayerScenario_Delegate_3()
		{
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)page, "Find…"));
		}

		internal void RunPrayerScenario_Delegate_5(Window w)
		{
			dialog = w;
			LocationSearchWindow obj = (LocationSearchWindow)(object)w;
			Assert.NotNull(obj.QueryBox);
			Shot((FrameworkElement)(object)obj, "prayer-location-search");
			((Window)obj).Close();
		}
	}

	[CompilerGenerated]
	private sealed class DisplayClass17_0
	{
		public CalendarsPage page;

		public Window dialog;

		internal void RunCalendarScenario_Delegate_2()
		{
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)page, "Add ICS subscription…"));
		}

		internal void RunCalendarScenario_Delegate_4(Window w)
		{
			dialog = w;
			IcsSubscriptionWindow obj = (IcsSubscriptionWindow)(object)w;
			obj.NameBox.Text = "Team calendar";
			obj.UrlBox.Text = "https://example.com/team.ics";
			Shot((FrameworkElement)(object)obj, "calendars-ics-dialog");
			Click(UiTest.ByContent<Button>((DependencyObject?)(object)obj, "Add subscription"));
		}
	}

	[CompilerGenerated]
	private sealed class FindDescendantsEnumerator35<T> : global::System.Collections.Generic.IEnumerable<T>, global::System.Collections.IEnumerable, global::System.Collections.Generic.IEnumerator<T>, global::System.Collections.IEnumerator, global::System.IDisposable where T : notnull, DependencyObject
	{
		private int Gen1_state;

		private T Gen2_current;

		private int GenL_initialThreadId;

		private DependencyObject root;

		public DependencyObject Gen3_root;

		private int countLocal2;

		private int iLocal3;

		private DependencyObject childLocal4;

		private global::System.Collections.Generic.IEnumerator<T> Gen7_wrap4;

		T global::System.Collections.Generic.IEnumerator<T>.Current
		{
			[DebuggerHidden]
			get
			{
				return Gen2_current;
			}
		}

		object global::System.Collections.IEnumerator.Current
		{
			[DebuggerHidden]
			get
			{
				return Gen2_current;
			}
		}

		[DebuggerHidden]
		public FindDescendantsEnumerator35(int Gen1_state)
		{
			this.Gen1_state = Gen1_state;
			GenL_initialThreadId = Environment.CurrentManagedThreadId;
		}

		[DebuggerHidden]
		void global::System.IDisposable.Dispose()
		{
			int num = Gen1_state;
			if (num == -3 || num == 2)
			{
				try
				{
				}
				finally
				{
					GeneratedFinally1();
				}
			}
		}

		private bool MoveNext()
		{
			try
			{
				switch (Gen1_state)
				{
				default:
					return false;
				case 0:
					Gen1_state = -1;
					countLocal2 = VisualTreeHelper.GetChildrenCount(root);
					iLocal3 = 0;
					goto IL_0109;
				case 1:
					Gen1_state = -1;
					goto IL_0090;
				case 2:
					{
						Gen1_state = -3;
						goto IL_00d6;
					}
					IL_0109:
					if (iLocal3 < countLocal2)
					{
						childLocal4 = VisualTreeHelper.GetChild(root, iLocal3);
						DependencyObject obj = childLocal4;
						T val = (T)(object)((obj is T) ? obj : null);
						if (val != null)
						{
							Gen2_current = val;
							Gen1_state = 1;
							return true;
						}
						goto IL_0090;
					}
					return false;
					IL_0090:
					Gen7_wrap4 = FindDescendants<T>(childLocal4).GetEnumerator();
					Gen1_state = -3;
					goto IL_00d6;
					IL_00d6:
					if (((global::System.Collections.IEnumerator)Gen7_wrap4).MoveNext())
					{
						T current = Gen7_wrap4.Current;
						Gen2_current = current;
						Gen1_state = 2;
						return true;
					}
					GeneratedFinally1();
					Gen7_wrap4 = null;
					childLocal4 = null;
					iLocal3++;
					goto IL_0109;
				}
			}
			catch
			{
				//try-fault
				((global::System.IDisposable)this).Dispose();
				throw;
			}
		}

		bool global::System.Collections.IEnumerator.MoveNext()
		{
			//ILSpy generated this explicit interface implementation from .override directive in MoveNext
			return this.MoveNext();
		}

		private void GeneratedFinally1()
		{
			Gen1_state = -1;
			if (Gen7_wrap4 != null)
			{
				((global::System.IDisposable)Gen7_wrap4).Dispose();
			}
		}

		[DebuggerHidden]
		void global::System.Collections.IEnumerator.Reset()
		{
			//IL_0000: Unknown result type (might be due to invalid IL or missing references)
			throw new NotSupportedException();
		}

		[DebuggerHidden]
		global::System.Collections.Generic.IEnumerator<T> global::System.Collections.Generic.IEnumerable<T>.GetEnumerator()
		{
			FindDescendantsEnumerator35<T> FindDescendantsEnumerator;
			if (Gen1_state == -2 && GenL_initialThreadId == Environment.CurrentManagedThreadId)
			{
				Gen1_state = 0;
				FindDescendantsEnumerator = this;
			}
			else
			{
				FindDescendantsEnumerator = new FindDescendantsEnumerator35<T>(0);
			}
			FindDescendantsEnumerator.root = Gen3_root;
			return FindDescendantsEnumerator;
		}

		[DebuggerHidden]
		global::System.Collections.IEnumerator global::System.Collections.IEnumerable.GetEnumerator()
		{
			return (global::System.Collections.IEnumerator)((global::System.Collections.Generic.IEnumerable<T>)this).GetEnumerator();
		}
	}

	private static readonly List<(string Name, bool Passed, string Detail)> Results = new List<(string Name, bool Passed, string Detail)>();

	private static string _outputDirectory = string.Empty;

	private static int _shotIndex;

	private static AppHost _host = null;

	private static PersistenceStore _store = null;

	private static MainViewModel _viewModel = null;

	private static WindowManager _manager = null;

	private static PopoverWindow? _popover;

	private static DashboardWindow? _dashboard;

	public static int Run(string outputDirectory, string dataDirectory)
	{
		_outputDirectory = outputDirectory;
		Directory.CreateDirectory(_outputDirectory);
		Directory.CreateDirectory(dataDirectory);
		foreach (var file in Directory.GetFiles(dataDirectory, "uitest-state.json")) File.Delete(file);

		var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
		ThemeService.Apply(app, dark: true);
		LocalizationService.Initialize(dataDirectory);
		_store = new PersistenceStore(dataDirectory);
		_store.State.Preferences.HasCompletedOnboarding = false;
		_store.State.Preferences.AppLanguage = "en";
		_store.Flush();
		LocalizationService.Apply("en");
		_host = new AppHost(_store);
		_host.PrayerTimesSource = new PrayerTimesAdapter(_store.PrayerCacheDirectory);
		var integrations = new IntegrationBridge(_store, _host);
		_host.Integrations = integrations;
		_host.CalendarSource = integrations.CalendarSource;
		_viewModel = new MainViewModel(_host);
		_manager = new WindowManager(_host, _viewModel);
		_host.Shell = _manager;
		_viewModel.Start();
		_host.Start();
		_host.Stop();
		SimulateActiveDesk(TimeSpan.FromMinutes(9));
		_viewModel.Refresh();
		_viewModel.RefreshCollections();
		Pump();

		RunOnboardingScenario();
		RunPopoverScenario();
		RunDashboardScenario();
		RunGeneralScenario();
		RunSoundAndHudScenario();
		RunExerciseScenario();
		RunPrayerScenario();
		RunCitySearchScenario();
		RunCalendarScenario();
		RunPersistenceScenario();
		RunAccessibilityScenario();
		RunTrayScenario();
		RunLanguageScenario();

		var passed = Results.Count(result => result.Passed);
		var report = new StringBuilder();
		report.AppendLine("Sukun UI test report");
		report.AppendLine(new string('=', 72));
		foreach (var result in Results)
		{
			report.AppendLine((result.Passed ? "PASS" : "FAIL") + "  " + result.Name
				+ (string.IsNullOrEmpty(result.Detail) ? string.Empty : " - " + result.Detail));
		}
		report.AppendLine(new string('-', 72));
		report.AppendLine("Passed: " + passed + "   Failed: " + (Results.Count - passed));
		var text = report.ToString();
		Console.WriteLine(text);
		File.WriteAllText(Path.Combine(_outputDirectory, "uitest-report.txt"), text);
		_host.Dispose();
		_manager.Dispose();
		integrations.Dispose();
		app.Shutdown();
		return passed == Results.Count ? 0 : 1;
	}
	private static void RunOnboardingScenario()
	{
		//IL_009d: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a7: Expected O, but got Unknown
		//IL_00b3: Unknown result type (might be due to invalid IL or missing references)
		//IL_00bd: Expected O, but got Unknown
		//IL_00c9: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d3: Expected O, but got Unknown
		//IL_00df: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e9: Expected O, but got Unknown
		//IL_00f5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ff: Expected O, but got Unknown
		//IL_010b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0115: Expected O, but got Unknown
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		_manager.ShowOnboarding();
		Pump();
		OnboardingWindow onboarding = Enumerable.FirstOrDefault<OnboardingWindow>(Enumerable.OfType<OnboardingWindow>((global::System.Collections.IEnumerable)Application.Current.Windows), (Func<OnboardingWindow, bool>)((OnboardingWindow w) => ((UIElement)w).IsVisible)) ?? throw new InvalidOperationException("onboarding did not open through the shell");
		((Window)onboarding).WindowStartupLocation = (WindowStartupLocation)0;
		((Window)onboarding).Left = 120.0;
		((Window)onboarding).Top = 80.0;
		Step("Onboarding opens on the welcome step", (Action)delegate
		{
			Assert.True(((UIElement)onboarding).IsVisible, "onboarding window should be visible");
			Assert.True(((UIElement)onboarding.StepOne).IsVisible, "first step should be visible");
			Assert.False(((UIElement)onboarding.StepTwo).IsVisible, "second step should be hidden");
			Assert.Equal("Continue", ((ContentControl)onboarding.NextButton).Content?.ToString());
			Shot((FrameworkElement)(object)onboarding, "onboarding-1-welcome");
		});
		Step("Continue exposes the rhythm step", (Action)delegate
		{
			//IL_0054: Unknown result type (might be due to invalid IL or missing references)
			//IL_005a: Invalid comparison between Unknown and I4
			Click(onboarding.NextButton);
			Pump();
			Assert.True(((UIElement)onboarding.StepTwo).IsVisible, "second step should be visible");
			Assert.False(((UIElement)onboarding.StepOne).IsVisible, "first step should be hidden");
			Assert.False((int)((UIElement)onboarding.BackButton).Visibility == 2, "back should be offered");
			Shot((FrameworkElement)(object)onboarding, "onboarding-2-rhythm");
		});
		Step("Interval, sitting cap and work hours accept input", (Action)delegate
		{
			SetRange(onboarding.IntervalSlider, 25.0);
			SetRange(onboarding.CapSlider, 90.0);
			((Selector)onboarding.StartBox).SelectedIndex = 9;
			((Selector)onboarding.EndBox).SelectedIndex = 17;
			Pump();
			Assert.Equal(25.0, ((RangeBase)onboarding.IntervalSlider).Value);
			Assert.Equal(90.0, ((RangeBase)onboarding.CapSlider).Value);
			Assert.Contains(onboarding.IntervalLabel.Text, "25");
			Shot((FrameworkElement)(object)onboarding, "onboarding-2-rhythm-edited");
		});
		Step("Continue exposes the Prayer First step", (Action)delegate
		{
			Click(onboarding.NextButton);
			Pump();
			Assert.True(((UIElement)onboarding.StepThree).IsVisible, "third step should be visible");
			Assert.Contains(((ContentControl)onboarding.NextButton).Content?.ToString() ?? string.Empty, "Start Sukun");
			Shot((FrameworkElement)(object)onboarding, "onboarding-3-prayer");
		});
		Step("Prayer First toggle and provider picker work", (Action)delegate
		{
			SetToggle(onboarding.PrayerSwitch, on: true);
			((Selector)onboarding.ProviderBox).SelectedIndex = 3;
			Pump();
			Assert.True(onboarding.PrayerSwitch.IsChecked == true, "prayer toggle should be on");
			Assert.Equal(3, ((Selector)onboarding.ProviderBox).SelectedIndex);
			Shot((FrameworkElement)(object)onboarding, "onboarding-3-prayer-enabled");
		});
		Step("Start Sukun completes onboarding and opens the popover", (Action)delegate
		{
			Click(onboarding.NextButton);
			Pump();
			Wait(400);
			Assert.False(((UIElement)onboarding).IsVisible, "onboarding should close");
			Assert.True(_store.State.Preferences.HasCompletedOnboarding, "onboarding flag should persist");
			Assert.Equal(25, _store.State.Preferences.MicroBreakIntervalMinutes);
			Assert.Equal(90, _store.State.Preferences.MaxContinuousSittingMinutes);
			Assert.Equal(9, _store.State.Preferences.StartHour);
			Assert.Equal(17, _store.State.Preferences.EndHour);
			Assert.True(_store.State.Preferences.Prayer.IsEnabled, "prayer should be enabled");
			Assert.Equal(PrayerScheduleSource.OfflineAstronomical, _store.State.Preferences.Prayer.Source);
			((Window)onboarding).Close();
		});
	}

	private static void RunPopoverScenario()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected O, but got Unknown
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Expected O, but got Unknown
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Expected O, but got Unknown
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Expected O, but got Unknown
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c8: Expected O, but got Unknown
		//IL_00e6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f1: Expected O, but got Unknown
		//IL_010f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0114: Unknown result type (might be due to invalid IL or missing references)
		//IL_011a: Expected O, but got Unknown
		//IL_0138: Unknown result type (might be due to invalid IL or missing references)
		//IL_013d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0143: Expected O, but got Unknown
		//IL_0161: Unknown result type (might be due to invalid IL or missing references)
		//IL_0166: Unknown result type (might be due to invalid IL or missing references)
		//IL_016c: Expected O, but got Unknown
		object obj = CompilerCache.Delegate_11_0;
		if (obj == null)
		{
			Action val = delegate
			{
				_host.Engine.Tick(new SignalSnapshot
				{
					Now = global::System.DateTime.Today.AddHours(23),
					HidIdleSeconds = 1.0,
					ScheduleInsight = _host.Schedule
				});
				Assert.Equal(ActivityState.OffDuty, _host.Engine.Mode.State);
				OffDutyReason offDuty = _host.Engine.Mode.OffDuty;
				bool condition = (uint)(offDuty - 1) <= 1u;
				Assert.True(condition, $"expected an off-schedule reason but was {_host.Engine.Mode.OffDuty}");
				_viewModel.Refresh();
				Assert.Equal("—", _viewModel.Countdown);
			};
			CompilerCache.Delegate_11_0 = val;
			obj = (object)val;
		}
		Step("Off-schedule hours keep reminders quiet", (Action)obj);
		object obj2 = CompilerCache.Delegate_11_1;
		if (obj2 == null)
		{
			Action val2 = delegate
			{
				//IL_009e: Unknown result type (might be due to invalid IL or missing references)
				_host.Preferences.RespectWorkHours = false;
				_host.Preferences.WeekdaysOnly = false;
				_host.ApplyPreferences(_host.Preferences);
				_host.Engine.Tick(new SignalSnapshot
				{
					Now = global::System.DateTime.Now,
					HidIdleSeconds = 1.0,
					ScheduleInsight = _host.Schedule,
					FrontmostAppCategory = WorkAppCategory.CodingAndWriting
				});
				Assert.Equal(ActivityState.Working, _host.Engine.Mode.State);
				SimulateActiveDesk(TimeSpan.FromMinutes(9.0));
				_viewModel.Refresh();
				Assert.True(Regex.IsMatch(_viewModel.Countdown, "^\\d{2}:\\d{2}$"), "countdown should be mm:ss but was '" + _viewModel.Countdown + "'");
			};
			CompilerCache.Delegate_11_1 = val2;
			obj2 = (object)val2;
		}
		Step("Leaving the schedule guard resumes the countdown", (Action)obj2);
		object obj3 = CompilerCache.Delegate_11_2;
		if (obj3 == null)
		{
			Action val3 = delegate
			{
				_popover = new PopoverWindow(_viewModel, _manager);
				((Window)_popover).WindowStartupLocation = (WindowStartupLocation)0;
				((Window)_popover).Left = 1300.0;
				((Window)_popover).Top = 120.0;
				((Window)_popover).Show();
				_viewModel.Refresh();
				Pump();
				Assert.True(((UIElement)_popover).IsVisible, "popover should be visible");
				string countdown = _viewModel.Countdown;
				Assert.True(Regex.IsMatch(countdown, "^\\d{2}:\\d{2}$"), "countdown should be mm:ss but was '" + countdown + "'");
				Assert.NotNull(FindTextBlock((DependencyObject?)(object)_popover, countdown), "countdown should be visible in the popover");
				Shot((FrameworkElement)(object)_popover, "popover-live");
			};
			CompilerCache.Delegate_11_2 = val3;
			obj3 = (object)val3;
		}
		Step("Tray activation shows the popover with a live countdown", (Action)obj3);
		object obj4 = CompilerCache.Delegate_11_3;
		if (obj4 == null)
		{
			Action val4 = delegate
			{
				//IL_0018: Unknown result type (might be due to invalid IL or missing references)
				Button? button = ByAutomationName<Button>((DependencyObject?)(object)_popover, "Pause or resume reminders") ?? throw new InvalidOperationException("pause button missing");
				Click(button);
				Pump();
				_viewModel.Refresh();
				Assert.True(_host.IsPaused, "manual pause should be active");
				Assert.Contains(_viewModel.PauseText, "Paused until");
				Shot((FrameworkElement)(object)_popover, "popover-paused");
				Click(button);
				Pump();
				Assert.False(_host.IsPaused, "resume should clear the pause");
			};
			CompilerCache.Delegate_11_3 = val4;
			obj4 = (object)val4;
		}
		Step("Pause and resume from the popover", (Action)obj4);
		object obj5 = CompilerCache.Delegate_11_4;
		if (obj5 == null)
		{
			Action val5 = delegate
			{
				//IL_004f: Unknown result type (might be due to invalid IL or missing references)
				//IL_0054: Unknown result type (might be due to invalid IL or missing references)
				//IL_0018: Unknown result type (might be due to invalid IL or missing references)
				Click(ById<Button>((DependencyObject?)(object)_popover, "Snooze15Button") ?? throw new InvalidOperationException("snooze missing"));
				global::System.DateTime? snoozedUntil = _host.Engine.SnoozedUntil;
				Assert.NotNull(snoozedUntil);
				TimeSpan val10 = snoozedUntil.Value - global::System.DateTime.Now;
				double totalMinutes = val10.TotalMinutes;
				Assert.True(totalMinutes > 13.0 && totalMinutes < 16.0, $"expected ~15 minutes, got {totalMinutes:0.0}");
			};
			CompilerCache.Delegate_11_4 = val5;
			obj5 = (object)val5;
		}
		Step("Snooze 15 minutes schedules a pause", (Action)obj5);
		object obj6 = CompilerCache.Delegate_11_5;
		if (obj6 == null)
		{
			Action val6 = delegate
			{
				Click(ById<Button>((DependencyObject?)(object)_popover, "TakeBreakButton"));
				Pump();
				OverlayWindow overlayWindow = Enumerable.FirstOrDefault<OverlayWindow>(Enumerable.OfType<OverlayWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
				Assert.NotNull(overlayWindow);
				Assert.True(((UIElement)overlayWindow).IsVisible, "overlay should be visible");
				Shot((FrameworkElement)(object)overlayWindow, "overlay-running");
			};
			CompilerCache.Delegate_11_5 = val6;
			obj6 = (object)val6;
		}
		Step("Take a calm break opens the full-screen overlay", (Action)obj6);
		object obj7 = CompilerCache.Delegate_11_6;
		if (obj7 == null)
		{
			Action val7 = delegate
			{
				//IL_0028: Unknown result type (might be due to invalid IL or missing references)
				OverlayWindow overlayWindow = Enumerable.First<OverlayWindow>(Enumerable.OfType<OverlayWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
				Click(ByContent<Button>((DependencyObject?)(object)overlayWindow, "Pause") ?? throw new InvalidOperationException("pause missing"));
				Pump();
				Assert.True(ByContent<Button>((DependencyObject?)(object)overlayWindow, "Resume") != null, "button should read Resume");
				Shot((FrameworkElement)(object)overlayWindow, "overlay-paused");
				Click(ByContent<Button>((DependencyObject?)(object)overlayWindow, "Resume"));
				Pump();
				Assert.True(ByContent<Button>((DependencyObject?)(object)overlayWindow, "Pause") != null, "button should read Pause again");
			};
			CompilerCache.Delegate_11_6 = val7;
			obj7 = (object)val7;
		}
		Step("Overlay pause/resume changes the control label", (Action)obj7);
		object obj8 = CompilerCache.Delegate_11_7;
		if (obj8 == null)
		{
			Action val8 = delegate
			{
				OverlayWindow root = Enumerable.First<OverlayWindow>(Enumerable.OfType<OverlayWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
				int breaksSkipped = _host.Stats.BreaksSkipped;
				Click(ByContent<Button>((DependencyObject?)(object)root, "Skip break"));
				Pump();
				Assert.False(_host.OverlayVisible, "overlay state should clear");
				Assert.True(_host.Stats.BreaksSkipped > breaksSkipped, "skip should be recorded");
			};
			CompilerCache.Delegate_11_7 = val8;
			obj8 = (object)val8;
		}
		Step("Skip closes the overlay and records the skip", (Action)obj8);
		object obj9 = CompilerCache.Delegate_11_8;
		if (obj9 == null)
		{
			Action val9 = delegate
			{
				Click(ById<Button>((DependencyObject?)(object)_popover, "OpenDashboardButton"));
				Pump();
				_dashboard = Enumerable.FirstOrDefault<DashboardWindow>(Enumerable.OfType<DashboardWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
				Assert.NotNull(_dashboard);
				Assert.True(((UIElement)_dashboard).IsVisible, "dashboard should be visible");
				Assert.Equal("Overview", _dashboard.PageTitleText.Text);
				Shot((FrameworkElement)(object)_dashboard, "dashboard-overview");
			};
			CompilerCache.Delegate_11_8 = val9;
			obj9 = (object)val9;
		}
		Step("Dashboard opens from the popover footer", (Action)obj9);
	}

	private static void RunDashboardScenario()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected O, but got Unknown
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Expected O, but got Unknown
		object obj = CompilerCache.Delegate_12_0;
		if (obj == null)
		{
			Action val = delegate
			{
				//IL_0018: Unknown result type (might be due to invalid IL or missing references)
				//IL_001d: Unknown result type (might be due to invalid IL or missing references)
				//IL_002e: Unknown result type (might be due to invalid IL or missing references)
				//IL_0033: Unknown result type (might be due to invalid IL or missing references)
				//IL_0044: Unknown result type (might be due to invalid IL or missing references)
				//IL_0049: Unknown result type (might be due to invalid IL or missing references)
				//IL_005a: Unknown result type (might be due to invalid IL or missing references)
				//IL_005f: Unknown result type (might be due to invalid IL or missing references)
				//IL_0070: Unknown result type (might be due to invalid IL or missing references)
				//IL_0075: Unknown result type (might be due to invalid IL or missing references)
				//IL_0086: Unknown result type (might be due to invalid IL or missing references)
				//IL_008b: Unknown result type (might be due to invalid IL or missing references)
				//IL_009c: Unknown result type (might be due to invalid IL or missing references)
				//IL_00a1: Unknown result type (might be due to invalid IL or missing references)
				//IL_00b6: Unknown result type (might be due to invalid IL or missing references)
				//IL_00bb: Unknown result type (might be due to invalid IL or missing references)
				//IL_00be: Unknown result type (might be due to invalid IL or missing references)
				//IL_00ca: Unknown result type (might be due to invalid IL or missing references)
				DashboardWindow dashboard = _dashboard;
				ValueTuple<string, string>[] array = new ValueTuple<string, string>[7]
				{
					new ValueTuple<string, string>("Insights", "Insights"),
					new ValueTuple<string, string>("Exercises", "Exercise Library"),
					new ValueTuple<string, string>("Prayer First", "Prayer First"),
					new ValueTuple<string, string>("Sound & Pacing", "Sound & Pacing"),
					new ValueTuple<string, string>("Calendars", "Calendars & Sensors"),
					new ValueTuple<string, string>("General", "General"),
					new ValueTuple<string, string>("About", "About Sukun")
				};
				for (int i = 0; i < array.Length; i++)
				{
					ValueTuple<string, string> val3 = array[i];
					string navLabel = val3.Item1;
					string item = val3.Item2;
					NavItem selectedItem = Enumerable.First<NavItem>(Enumerable.OfType<NavItem>((global::System.Collections.IEnumerable)((ItemsControl)dashboard.NavList).Items), (Func<NavItem, bool>)((NavItem navItem) => navItem.Title == navLabel));
					((Selector)dashboard.NavList).SelectedItem = selectedItem;
					Pump();
					Assert.Equal(item, dashboard.PageTitleText.Text);
					Assert.NotNull(dashboard.PageHost.Content);
					Shot((FrameworkElement)(object)dashboard, "dashboard-" + Slug(navLabel));
				}
				((Selector)dashboard.NavList).SelectedIndex = 0;
				Pump();
			};
			CompilerCache.Delegate_12_0 = val;
			obj = (object)val;
		}
		Step("Every dashboard page renders from the sidebar", (Action)obj);
		object obj2 = CompilerCache.Delegate_12_1;
		if (obj2 == null)
		{
			Action val2 = delegate
			{
				DashboardWindow? dashboard = _dashboard;
				Assert.True(ThemeService.IsDark, "harness starts dark");
				Click(ByContent<Button>((DependencyObject?)(object)dashboard, "Toggle theme"));
				Pump();
				Assert.False(ThemeService.IsDark, "theme should be light");
				Assert.Equal("light", _host.Preferences.AppTheme, "explicit theme choice should persist");
				Shot((FrameworkElement)(object)dashboard, "dashboard-overview-light");
				Click(ByContent<Button>((DependencyObject?)(object)dashboard, "Toggle theme"));
				Pump();
				Assert.True(ThemeService.IsDark, "theme should return to dark");
				Assert.Equal("dark", _host.Preferences.AppTheme, "dark choice should persist");
			};
			CompilerCache.Delegate_12_1 = val2;
			obj2 = (object)val2;
		}
		Step("Theme toggle switches to the light palette and back", (Action)obj2);
	}

	private static void RunGeneralScenario()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected O, but got Unknown
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Expected O, but got Unknown
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Expected O, but got Unknown
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Expected O, but got Unknown
		object obj = CompilerCache.Delegate_13_0;
		if (obj == null)
		{
			Action val = delegate
			{
				Navigate("General");
				GeneralPage generalPage = (GeneralPage)_dashboard.PageHost.Content;
				Pump();
				Assert.True(generalPage.EnabledSwitch.IsChecked == true, "reminders should be enabled");
				Assert.Equal(25.0, ((RangeBase)generalPage.IntervalSlider).Value);
				Assert.Equal(90.0, ((RangeBase)generalPage.SittingCapSlider).Value);
				Assert.Contains(generalPage.IntervalLabel.Text, "25");
			};
			CompilerCache.Delegate_13_0 = val;
			obj = (object)val;
		}
		Step("General page reflects the onboarding choices", (Action)obj);
		object obj2 = CompilerCache.Delegate_13_1;
		if (obj2 == null)
		{
			Action val2 = delegate
			{
				Navigate("General");
				GeneralPage obj5 = (GeneralPage)_dashboard.PageHost.Content;
				SetToggle(obj5.EnabledSwitch, on: false);
				Pump();
				_host.Engine.Tick(new SignalSnapshot
				{
					Now = global::System.DateTime.Now,
					HidIdleSeconds = 1.0,
					ScheduleInsight = _host.Schedule
				});
				Assert.False(_host.Preferences.IsEnabled, "preference should be false");
				Assert.Equal(OffDutyReason.PausedByUser, _host.Engine.Mode.OffDuty);
				Shot((FrameworkElement)(object)_dashboard, "general-disabled");
				SetToggle(obj5.EnabledSwitch, on: true);
				Pump();
				Assert.True(_host.Preferences.IsEnabled, "reminders should be enabled again");
			};
			CompilerCache.Delegate_13_1 = val2;
			obj2 = (object)val2;
		}
		Step("Disabling reminders turns the engine off-duty", (Action)obj2);
		object obj3 = CompilerCache.Delegate_13_2;
		if (obj3 == null)
		{
			Action val3 = delegate
			{
				Navigate("General");
				GeneralPage obj5 = (GeneralPage)_dashboard.PageHost.Content;
				SetRange(obj5.IntervalSlider, 45.0);
				Pump();
				Assert.Equal(45, _host.Preferences.MicroBreakIntervalMinutes);
				Assert.Contains(obj5.IntervalLabel.Text, "45");
				Shot((FrameworkElement)(object)_dashboard, "general-interval-45");
				SetRange(obj5.IntervalSlider, 25.0);
			};
			CompilerCache.Delegate_13_2 = val3;
			obj3 = (object)val3;
		}
		Step("Changing the interval slider persists a new cadence", (Action)obj3);
		object obj4 = CompilerCache.Delegate_13_3;
		if (obj4 == null)
		{
			Action val4 = delegate
			{
				Navigate("General");
				Click(ByContent<Button>((DependencyObject?)(object)_dashboard, "Replay the welcome tour"));
				Pump();
				OnboardingWindow onboardingWindow = Enumerable.FirstOrDefault<OnboardingWindow>(Enumerable.OfType<OnboardingWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
				Assert.NotNull(onboardingWindow);
				Assert.True(((UIElement)onboardingWindow).IsVisible, "onboarding should reopen");
				Shot((FrameworkElement)(object)onboardingWindow, "general-replay-onboarding");
				((Window)onboardingWindow).Close();
				_host.Preferences.HasCompletedOnboarding = true;
				_host.Save();
				Pump();
			};
			CompilerCache.Delegate_13_3 = val4;
			obj4 = (object)val4;
		}
		Step("Replay the welcome tour reopens onboarding and can be dismissed", (Action)obj4);
	}

	private static void RunSoundAndHudScenario()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected O, but got Unknown
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Expected O, but got Unknown
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Expected O, but got Unknown
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Expected O, but got Unknown
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c8: Expected O, but got Unknown
		object obj = CompilerCache.Delegate_14_0;
		if (obj == null)
		{
			Action val = delegate
			{
				Navigate("Sound & Pacing");
				ScrollViewer obj6 = Enumerable.FirstOrDefault<ScrollViewer>((global::System.Collections.Generic.IEnumerable<ScrollViewer>)Enumerable.OrderByDescending<ScrollViewer, double>(FindDescendants<ScrollViewer>((DependencyObject)(object)_dashboard), (Func<ScrollViewer, double>)((ScrollViewer s) => ((FrameworkElement)s).ActualWidth)));
				if (obj6 != null)
				{
					obj6.ScrollToEnd();
				}
				Pump();
				Shot((FrameworkElement)(object)_dashboard, "sound-live-previews");
				object content = _dashboard.PageHost.Content;
				Click(ById<Button>((DependencyObject?)((content is DependencyObject) ? content : null), "PreviewStretchHud"));
				Pump();
				HudWindow hudWindow = Enumerable.FirstOrDefault<HudWindow>(Enumerable.OfType<HudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
				Assert.NotNull(hudWindow);
				Assert.True(((UIElement)hudWindow).IsVisible, "HUD should be visible");
				Assert.True(ByContent<Button>((DependencyObject?)(object)hudWindow, "Start stretch") != null, "HUD should offer Start now");
				Shot((FrameworkElement)(object)hudWindow, "hud-stretch-preview");
				Click(ById<Button>((DependencyObject)(object)hudWindow, "HudCollapse"));
				Pump();
				Assert.NotNull(ById<Button>((DependencyObject)(object)hudWindow, "HudCompact"), "collapsed HUD should expose an ambient token");
				Shot((FrameworkElement)(object)hudWindow, "hud-stretch-collapsed");
				Click(ById<Button>((DependencyObject)(object)hudWindow, "HudCompact"));
				Pump();
				Assert.True(ByContent<Button>((DependencyObject?)(object)hudWindow, "Start stretch") != null, "expanded HUD should restore actions");
			};
			CompilerCache.Delegate_14_0 = val;
			obj = (object)val;
		}
		Step("Stretch HUD preview shows a non-activating reminder", (Action)obj);
		object obj2 = CompilerCache.Delegate_14_1;
		if (obj2 == null)
		{
			Action val2 = delegate
			{
				Click(ByContent<Button>((DependencyObject?)(object)Enumerable.First<HudWindow>(Enumerable.OfType<HudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows)), "Start stretch"));
				Pump();
				OverlayWindow overlayWindow = Enumerable.FirstOrDefault<OverlayWindow>(Enumerable.OfType<OverlayWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
				Assert.NotNull(overlayWindow);
				Assert.True(((UIElement)overlayWindow).IsVisible, "overlay should open from the HUD");
				Shot((FrameworkElement)(object)overlayWindow, "overlay-from-hud");
				Click(ByContent<Button>((DependencyObject?)(object)overlayWindow, "Skip break"));
				Pump();
			};
			CompilerCache.Delegate_14_1 = val2;
			obj2 = (object)val2;
		}
		Step("Start now on the HUD opens the guided overlay", (Action)obj2);
		object obj3 = CompilerCache.Delegate_14_2;
		if (obj3 == null)
		{
			Action val3 = delegate
			{
				Navigate("Sound & Pacing");
				object content = _dashboard.PageHost.Content;
				Click(ById<Button>((DependencyObject?)((content is DependencyObject) ? content : null), "PreviewStretchHud"));
				Pump();
				Click(ByContent<Button>((DependencyObject?)(object)Enumerable.First<HudWindow>(Enumerable.OfType<HudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows)), "Remind me in 5 min"));
				Wait(400);
				Assert.False(Enumerable.Any<HudWindow>(Enumerable.OfType<HudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows), (Func<HudWindow, bool>)((HudWindow w) => ((UIElement)w).IsVisible)), "HUD should be gone after snoozing");
			};
			CompilerCache.Delegate_14_2 = val3;
			obj3 = (object)val3;
		}
		Step("Snooze from the HUD closes it", (Action)obj3);
		object obj4 = CompilerCache.Delegate_14_3;
		if (obj4 == null)
		{
			Action val4 = delegate
			{
				Navigate("Sound & Pacing");
				object content = _dashboard.PageHost.Content;
				Click(ById<Button>((DependencyObject?)((content is DependencyObject) ? content : null), "PreviewEyeHud"));
				Pump();
				HudWindow hudWindow = Enumerable.First<HudWindow>(Enumerable.OfType<HudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
				Assert.True(((UIElement)hudWindow).IsVisible);
				Assert.NotNull(FindTextBlock((DependencyObject?)(object)hudWindow, "20-20-20 Eye Reset"));
				Assert.True(ByContent<Button>((DependencyObject?)(object)hudWindow, "Do it now") != null, "eye HUD should say Do it now");
				Shot((FrameworkElement)(object)hudWindow, "hud-eye-preview");
				Click(ByAutomationName<Button>((DependencyObject?)(object)hudWindow, "Dismiss reminder"));
				Pump();
			};
			CompilerCache.Delegate_14_3 = val4;
			obj4 = (object)val4;
		}
		Step("Eye-reset HUD preview uses the eye exercise", (Action)obj4);
		object obj5 = CompilerCache.Delegate_14_4;
		if (obj5 == null)
		{
			Action val5 = delegate
			{
				Navigate("Sound & Pacing");
				object content = _dashboard.PageHost.Content;
				Click(ById<Button>((DependencyObject?)((content is DependencyObject) ? content : null), "PreviewPrayerHud"));
				Pump();
				PrayerHudWindow prayerHudWindow = Enumerable.First<PrayerHudWindow>(Enumerable.OfType<PrayerHudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
				Assert.True(((UIElement)prayerHudWindow).IsVisible);
				int count = ((global::System.Collections.Generic.IReadOnlyCollection<PrayerName>)_host.PrayerEngine.CompletedPrayersToday).Count;
				Shot((FrameworkElement)(object)prayerHudWindow, "hud-prayer-preview");
				Click(ById<Button>((DependencyObject)(object)prayerHudWindow, "HudCollapse"));
				Pump();
				Assert.NotNull(ById<Button>((DependencyObject)(object)prayerHudWindow, "HudCompact"), "collapsed prayer HUD should expose an ambient token");
				Shot((FrameworkElement)(object)prayerHudWindow, "hud-prayer-collapsed");
				Click(ById<Button>((DependencyObject)(object)prayerHudWindow, "HudCompact"));
				Pump();
				Click(ByContent<Button>((DependencyObject?)(object)prayerHudWindow, "Mark as prayed"));
				Wait(400);
				Assert.True(((global::System.Collections.Generic.IReadOnlyCollection<PrayerName>)_host.PrayerEngine.CompletedPrayersToday).Count > count, "marking a prayer should record completion");
				Assert.False(Enumerable.Any<PrayerHudWindow>(Enumerable.OfType<PrayerHudWindow>((global::System.Collections.IEnumerable)Application.Current.Windows), (Func<PrayerHudWindow, bool>)((PrayerHudWindow w) => ((UIElement)w).IsVisible)), "prayer HUD should close after marking");
			};
			CompilerCache.Delegate_14_4 = val5;
			obj5 = (object)val5;
		}
		Step("Prayer HUD preview can mark the prayer prayed", (Action)obj5);
	}

	private static void RunExerciseScenario()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected O, but got Unknown
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Expected O, but got Unknown
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Expected O, but got Unknown
		object obj = CompilerCache.Delegate_15_0;
		if (obj == null)
		{
			Action val = delegate
			{
				Navigate("Exercises");
				ExerciseLibraryPage obj4 = (ExerciseLibraryPage)_dashboard.PageHost.Content;
				ClickToggle(Enumerable.First<ToggleButton>(FindDescendants<ToggleButton>((DependencyObject)(object)obj4), (Func<ToggleButton, bool>)((ToggleButton t) => ((ContentControl)t).Content?.ToString() == "Neck")));
				Pump();
				global::System.Collections.IEnumerable itemsSource = obj4.ExerciseList.ItemsSource;
				int actual = ((itemsSource != null) ? Enumerable.Count<object>(Enumerable.Cast<object>(itemsSource)) : 0);
				Assert.Equal(2, actual);
				Shot((FrameworkElement)(object)obj4, "exercises-neck");
			};
			CompilerCache.Delegate_15_0 = val;
			obj = (object)val;
		}
		Step("Region filter narrows the exercise library", (Action)obj);
		// Lottie pilot: the neck filter contains chin tucks first, so this exercises the shared asset path.
		Step("Chin Lottie asset renders in the real overlay", delegate
		{
			ExerciseLibraryPage page = (ExerciseLibraryPage)_dashboard.PageHost.Content;
			Click(Enumerable.First<Button>(FindDescendants<Button>((DependencyObject)(object)page), (Func<Button, bool>)((Button b) => (((ContentControl)b).Content?.ToString() ?? "") == "Start now")));
			Pump();
			OverlayWindow overlay = Enumerable.FirstOrDefault<OverlayWindow>(Enumerable.OfType<OverlayWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
			Assert.NotNull(overlay, "Lottie pilot overlay should open");
			Shot((FrameworkElement)(object)overlay, "overlay-lottie-chin");
			Click(ByContent<Button>((DependencyObject?)(object)overlay, "Skip break"));
			Pump();
			var neckStarts = FindDescendants<Button>((DependencyObject)(object)page)
				.Where(b => (((ContentControl)b).Content?.ToString() ?? "") == "Start now").ToList();
			Click(neckStarts[1]);
			Pump();
			OverlayWindow strokeOverlay = Enumerable.FirstOrDefault<OverlayWindow>(Enumerable.OfType<OverlayWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
			Assert.NotNull(strokeOverlay, "Stroke pose overlay should open");
			Pump();
			global::System.Threading.Thread.Sleep(250);
			Pump();
			Shot((FrameworkElement)(object)strokeOverlay, "overlay-lateral-neck");
			Click(ByContent<Button>((DependencyObject?)(object)strokeOverlay, "Skip break"));
			Pump();
		});
		object obj2 = CompilerCache.Delegate_15_1;
		if (obj2 == null)
		{
			Action val2 = delegate
			{
				ExerciseLibraryPage exerciseLibraryPage = (ExerciseLibraryPage)_dashboard.PageHost.Content;
				ClickToggle(Enumerable.First<ToggleButton>(FindDescendants<ToggleButton>((DependencyObject)(object)exerciseLibraryPage), (Func<ToggleButton, bool>)((ToggleButton t) => ((ContentControl)t).Content?.ToString() == "All regions")));
				Pump();
				global::System.Collections.IEnumerable itemsSource = exerciseLibraryPage.ExerciseList.ItemsSource;
				Assert.Equal(13, (itemsSource != null) ? Enumerable.Count<object>(Enumerable.Cast<object>(itemsSource)) : 0);
			};
			CompilerCache.Delegate_15_1 = val2;
			obj2 = (object)val2;
		}
		Step("All regions restores the full catalog", (Action)obj2);
		object obj3 = CompilerCache.Delegate_15_2;
		if (obj3 == null)
		{
			Action val3 = delegate
			{
				Click(Enumerable.First<Button>(FindDescendants<Button>((DependencyObject)(object)(ExerciseLibraryPage)_dashboard.PageHost.Content), (Func<Button, bool>)((Button b) => (((ContentControl)b).Content?.ToString() ?? "") == "Start now")));
				Pump();
				OverlayWindow overlayWindow = Enumerable.FirstOrDefault<OverlayWindow>(Enumerable.OfType<OverlayWindow>((global::System.Collections.IEnumerable)Application.Current.Windows));
				Assert.NotNull(overlayWindow);
				Shot((FrameworkElement)(object)overlayWindow, "overlay-from-library");
				Click(ByContent<Button>((DependencyObject?)(object)overlayWindow, "Skip break"));
				Pump();
			};
			CompilerCache.Delegate_15_2 = val3;
			obj3 = (object)val3;
		}
		Step("Start now on an exercise card opens the overlay", (Action)obj3);
	}

	private static void RunPrayerScenario()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected O, but got Unknown
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Expected O, but got Unknown
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Expected O, but got Unknown
		object obj = CompilerCache.Delegate_16_0;
		if (obj == null)
		{
			Action val = delegate
			{
				Navigate("Prayer First");
				PrayerPage obj4 = (PrayerPage)_dashboard.PageHost.Content;
				Pump();
				Assert.Equal(5, ((Collection<PrayerRowViewModel>)(object)_viewModel.PrayerRows).Count);
				Assert.True(obj4.PrayerSwitch.IsChecked == true, "prayer should be enabled from onboarding");
				Shot((FrameworkElement)(object)_dashboard, "prayer-configured");
			};
			CompilerCache.Delegate_16_0 = val;
			obj = (object)val;
		}
		Step("Prayer page lists today's five obligatory prayers", (Action)obj);
		object obj2 = CompilerCache.Delegate_16_1;
		if (obj2 == null)
		{
			Action val2 = delegate
			{
				Navigate("Prayer First");
				PrayerPage obj4 = (PrayerPage)_dashboard.PageHost.Content;
				((Selector)obj4.SourceBox).SelectedIndex = 2;
				Pump();
				Assert.Equal(PrayerScheduleSource.AlAdhan, _host.Preferences.Prayer.Source);
				((Selector)obj4.SourceBox).SelectedIndex = 3;
				Pump();
				Assert.Equal(PrayerScheduleSource.OfflineAstronomical, _host.Preferences.Prayer.Source);
			};
			CompilerCache.Delegate_16_1 = val2;
			obj2 = (object)val2;
		}
		Step("Switching the provider updates preferences", (Action)obj2);
		object obj3 = CompilerCache.Delegate_16_2;
		if (obj3 == null)
		{
			Action val3 = delegate
			{
				//IL_0038: Unknown result type (might be due to invalid IL or missing references)
				//IL_006d: Expected O, but got Unknown
				Navigate("Prayer First");
				PrayerPage page = (PrayerPage)_dashboard.PageHost.Content;
				Window dialog = null;
				RunModal((Action)delegate
				{
					Click(ByContent<Button>((DependencyObject?)(object)page, "Find…"));
				}, () => (Window?)(object)Enumerable.FirstOrDefault<LocationSearchWindow>(Enumerable.OfType<LocationSearchWindow>((global::System.Collections.IEnumerable)Application.Current.Windows)), delegate(Window w)
				{
					dialog = w;
					LocationSearchWindow obj4 = (LocationSearchWindow)(object)w;
					Assert.NotNull(obj4.QueryBox);
					Shot((FrameworkElement)(object)obj4, "prayer-location-search");
					((Window)obj4).Close();
				});
				Assert.NotNull(dialog, "location dialog should have opened");
				Pump();
			};
			CompilerCache.Delegate_16_2 = val3;
			obj3 = (object)val3;
		}
		Step("Location search dialog opens and closes cleanly", (Action)obj3);
	}

	private static void RunCalendarScenario()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected O, but got Unknown
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Expected O, but got Unknown
		object obj = CompilerCache.Delegate_17_0;
		if (obj == null)
		{
			Action val = delegate
			{
				//IL_0038: Unknown result type (might be due to invalid IL or missing references)
				//IL_006d: Expected O, but got Unknown
				//IL_00a6: Unknown result type (might be due to invalid IL or missing references)
				Navigate("Calendars");
				CalendarsPage page = (CalendarsPage)_dashboard.PageHost.Content;
				Window dialog = null;
				RunModal((Action)delegate
				{
					Click(ByContent<Button>((DependencyObject?)(object)page, "Add ICS subscription…"));
				}, () => (Window?)(object)Enumerable.FirstOrDefault<IcsSubscriptionWindow>(Enumerable.OfType<IcsSubscriptionWindow>((global::System.Collections.IEnumerable)Application.Current.Windows)), delegate(Window w)
				{
					dialog = w;
					IcsSubscriptionWindow obj3 = (IcsSubscriptionWindow)(object)w;
					obj3.NameBox.Text = "Team calendar";
					obj3.UrlBox.Text = "https://example.com/team.ics";
					Shot((FrameworkElement)(object)obj3, "calendars-ics-dialog");
					Click(ByContent<Button>((DependencyObject?)(object)obj3, "Add subscription"));
				});
				Pump();
				global::System.Collections.Generic.IReadOnlyList<ValueTuple<string, string>> readOnlyList = _host.Integrations?.Subscriptions ?? global::System.Array.Empty<ValueTuple<string, string>>();
				Assert.Equal(1, ((global::System.Collections.Generic.IReadOnlyCollection<ValueTuple<string, string>>)readOnlyList).Count);
				Assert.Equal("Team calendar", readOnlyList[0].Item1);
				Pump();
				Assert.Equal(1, ((CollectionView)page.SubscriptionList.Items).Count);
				Shot((FrameworkElement)(object)_dashboard, "calendars-with-subscription");
			};
			CompilerCache.Delegate_17_0 = val;
			obj = (object)val;
		}
		Step("ICS subscription dialog stores a feed", (Action)obj);
		object obj2 = CompilerCache.Delegate_17_1;
		if (obj2 == null)
		{
			Action val2 = delegate
			{
				Navigate("Calendars");
				CalendarsPage obj3 = (CalendarsPage)_dashboard.PageHost.Content;
				SetToggle(obj3.GraphSwitch, on: true);
				Pump();
				Assert.True(_host.Preferences.UseMicrosoft365, "M365 preference should be on");
				SetToggle(obj3.GraphSwitch, on: false);
				Pump();
				Assert.False(_host.Preferences.UseMicrosoft365, "M365 preference should be off");
			};
			CompilerCache.Delegate_17_1 = val2;
			obj2 = (object)val2;
		}
		Step("Microsoft 365 switch persists the opt-in", (Action)obj2);
	}

	private static void RunLanguageScenario()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected O, but got Unknown
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Expected O, but got Unknown
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Expected O, but got Unknown
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_0099: Unknown result type (might be due to invalid IL or missing references)
		//IL_009f: Expected O, but got Unknown
		//IL_00bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c8: Expected O, but got Unknown
		//IL_00e6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00eb: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f1: Expected O, but got Unknown
		object obj = CompilerCache.Delegate_18_0;
		if (obj == null)
		{
			Action val = delegate
			{
				Navigate("General");
				GeneralPage obj7 = (GeneralPage)_dashboard.PageHost.Content;
				object selectedItem = Enumerable.First<object>((global::System.Collections.Generic.IEnumerable<object>)Enumerable.ToList<object>(Enumerable.Cast<object>(((ItemsControl)obj7.LanguageBox).ItemsSource)), (Func<object, bool>)delegate(object item)
				{
					PropertyInfo property = item.GetType().GetProperty("Code");
					return ((property != null) ? property.GetValue(item) : null) as string == "bs";
				});
				((Selector)obj7.LanguageBox).SelectedItem = selectedItem;
				Pump();
				Assert.Equal("bs", _host.Preferences.AppLanguage);
				Assert.Contains(_dashboard.PageTitleText.Text, "Općenito");
				Shot((FrameworkElement)(object)_dashboard, "language-picker-bosnian");
			};
			CompilerCache.Delegate_18_0 = val;
			obj = (object)val;
		}
		Step("Language picker switches the app through the General page", (Action)obj);
		object obj2 = CompilerCache.Delegate_18_1;
		if (obj2 == null)
		{
			Action val2 = delegate
			{
				//IL_0099: Unknown result type (might be due to invalid IL or missing references)
				_host.SetLanguage("bs");
				Pump();
				_dashboard.Navigate("overview");
				Pump();
				Assert.Equal("bs", Loc.Current.Code);
				Assert.Equal(Loc.T("nav.overview"), _dashboard.PageTitleText.Text);
				Assert.True(Enumerable.First<NavItem>(Enumerable.OfType<NavItem>((global::System.Collections.IEnumerable)((ItemsControl)_dashboard.NavList).Items)).Title != "Overview", "navigation should be translated");
				Assert.Equal<FlowDirection>((FlowDirection)0, ((FrameworkElement)_dashboard).FlowDirection);
				Shot((FrameworkElement)(object)_dashboard, "language-bosnian");
			};
			CompilerCache.Delegate_18_1 = val2;
			obj2 = (object)val2;
		}
		Step("Bosnian switches the interface without a restart", (Action)obj2);
		object obj3 = CompilerCache.Delegate_18_2;
		if (obj3 == null)
		{
			Action val3 = delegate
			{
				//IL_002e: Unknown result type (might be due to invalid IL or missing references)
				_host.SetLanguage("ar");
				Pump();
				_dashboard.Navigate("overview");
				Pump();
				Assert.Equal<FlowDirection>((FlowDirection)1, ((FrameworkElement)_dashboard).FlowDirection);
				Assert.True(ContainsArabic(Loc.T("nav.overview")), "Arabic catalog should be active");
				Shot((FrameworkElement)(object)_dashboard, "language-arabic-rtl");
			};
			CompilerCache.Delegate_18_2 = val3;
			obj3 = (object)val3;
		}
		Step("Arabic flips the window to right-to-left", (Action)obj3);
		object obj4 = CompilerCache.Delegate_18_3;
		if (obj4 == null)
		{
			Action val4 = delegate
			{
				//IL_002e: Unknown result type (might be due to invalid IL or missing references)
				_host.SetLanguage("ur");
				Pump();
				_dashboard.Navigate("overview");
				Pump();
				Assert.Equal<FlowDirection>((FlowDirection)1, ((FrameworkElement)_dashboard).FlowDirection);
				Assert.True(ContainsArabic(Loc.T("nav.overview")), "Urdu catalog should be active");
				Shot((FrameworkElement)(object)_dashboard, "language-urdu-rtl");
			};
			CompilerCache.Delegate_18_3 = val4;
			obj4 = (object)val4;
		}
		Step("Urdu renders right-to-left", (Action)obj4);
		object obj5 = CompilerCache.Delegate_18_4;
		if (obj5 == null)
		{
			Action val5 = delegate
			{
				//IL_002e: Unknown result type (might be due to invalid IL or missing references)
				_host.SetLanguage("de");
				Pump();
				_dashboard.Navigate("overview");
				Pump();
				Assert.Equal<FlowDirection>((FlowDirection)0, ((FrameworkElement)_dashboard).FlowDirection);
				Assert.Equal("de", _host.Preferences.AppLanguage);
				_host.Save();
				_store.Flush();
				PersistenceStore persistenceStore = new PersistenceStore(_host.Store.DirectoryPath);
				Assert.Equal("de", persistenceStore.State.Preferences.AppLanguage);
				persistenceStore.Dispose();
				Shot((FrameworkElement)(object)_dashboard, "language-german");
			};
			CompilerCache.Delegate_18_4 = val5;
			obj5 = (object)val5;
		}
		Step("German stays left-to-right and persists", (Action)obj5);
		object obj6 = CompilerCache.Delegate_18_5;
		if (obj6 == null)
		{
			Action val6 = delegate
			{
				//IL_002e: Unknown result type (might be due to invalid IL or missing references)
				_host.SetLanguage("en");
				Pump();
				_dashboard.Navigate("overview");
				Pump();
				Assert.Equal<FlowDirection>((FlowDirection)0, ((FrameworkElement)_dashboard).FlowDirection);
				Assert.Equal("Overview", _dashboard.PageTitleText.Text);
				Shot((FrameworkElement)(object)_dashboard, "language-english-restored");
			};
			CompilerCache.Delegate_18_5 = val6;
			obj6 = (object)val6;
		}
		Step("English restores left-to-right layout", (Action)obj6);
	}

	private static bool ContainsArabic(string text)
	{
		return Enumerable.Any<char>((global::System.Collections.Generic.IEnumerable<char>)text, (Func<char, bool>)delegate(char c)
		{
			if (c >= 'ݐ')
			{
				if (c >= 'ﭐ')
				{
					if (c <= '﷿')
					{
						goto IL_0034;
					}
				}
				else if (c <= 'ݿ')
				{
					goto IL_0034;
				}
			}
			else if (c >= '\u0600' && c <= 'ۿ')
			{
				goto IL_0034;
			}
			return false;
			IL_0034:
			return true;
		});
	}

	private static void RunPersistenceScenario()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected O, but got Unknown
		object obj = CompilerCache.Delegate_20_0;
		if (obj == null)
		{
			Action val = delegate
			{
				_host.Save();
				_store.Flush();
				PersistenceStore persistenceStore = new PersistenceStore(_host.Store.DirectoryPath);
				Assert.True(persistenceStore.State.Preferences.HasCompletedOnboarding, "onboarding flag should persist");
				Assert.Equal(25, persistenceStore.State.Preferences.MicroBreakIntervalMinutes);
				Assert.Equal(90, persistenceStore.State.Preferences.MaxContinuousSittingMinutes);
				Assert.Equal(PrayerScheduleSource.OfflineAstronomical, persistenceStore.State.Preferences.Prayer.Source);
				Assert.Equal(1, persistenceStore.State.Integrations.IcsSubscriptions.Count);
				Assert.Equal("Team calendar", persistenceStore.State.Integrations.IcsSubscriptions[0].Name);
				persistenceStore.Dispose();
			};
			CompilerCache.Delegate_20_0 = val;
			obj = (object)val;
		}
		Step("Preferences survive a host restart", (Action)obj);
	}

	private static void RunAccessibilityScenario()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected O, but got Unknown
		object obj = CompilerCache.Delegate_21_0;
		if (obj == null)
		{
			Action val = delegate
			{
				Assert.NotNull(ByAutomationName<Button>((DependencyObject?)(object)_popover, "Pause or resume reminders"));
				Assert.NotNull(ByAutomationName<Button>((DependencyObject?)(object)_popover, "Open settings and dashboard"));
				Assert.NotNull(ByAutomationName<Button>((DependencyObject?)(object)_popover, "Close popover"));
				Assert.True(((CollectionView)((ItemsControl)_dashboard.NavList).Items).Count == 8, "sidebar should expose eight destinations");
				List<string> val2 = Enumerable.ToList<string>(Enumerable.Select<NavItem, string>(Enumerable.OfType<NavItem>((global::System.Collections.IEnumerable)((ItemsControl)_dashboard.NavList).Items), (Func<NavItem, string>)((NavItem i) => i.Title)));
				Assert.Contains(string.Join(",", (global::System.Collections.Generic.IEnumerable<string>)val2), "Prayer First");
			};
			CompilerCache.Delegate_21_0 = val;
			obj = (object)val;
		}
		Step("Icon-only controls expose accessible names", (Action)obj);
	}

	private static void RunTrayScenario()
	{
		//IL_0019: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Expected O, but got Unknown
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Expected O, but got Unknown
		object obj = CompilerCache.Delegate_22_0;
		if (obj == null)
		{
			Action val = delegate
			{
				_manager.Initialize();
				Pump();
				Assert.True(condition: true);
			};
			CompilerCache.Delegate_22_0 = val;
			obj = (object)val;
		}
		Step("Tray icon and global shortcut initialize", (Action)obj);
		object obj2 = CompilerCache.Delegate_22_1;
		if (obj2 == null)
		{
			Action val2 = delegate
			{
				_manager.ShowPopover();
				Pump();
				Assert.True(_manager.IsPopoverVisible, "popover should show through the tray action");
				Assert.True(Enumerable.Any<PopoverWindow>(Enumerable.OfType<PopoverWindow>((global::System.Collections.IEnumerable)Application.Current.Windows), (Func<PopoverWindow, bool>)((PopoverWindow w) => ((UIElement)w).IsVisible)), "a popover window should be visible");
				_manager.HidePopover();
				Pump();
				Assert.False(_manager.IsPopoverVisible, "popover should hide");
			};
			CompilerCache.Delegate_22_1 = val2;
			obj2 = (object)val2;
		}
		Step("Tray activation path toggles the popover", (Action)obj2);
	}

	private static void Step(string name, Action action)
	{
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_003c: Unknown result type (might be due to invalid IL or missing references)
		try
		{
			action.Invoke();
			Results.Add(new ValueTuple<string, bool, string>(name, true, string.Empty));
			Console.WriteLine("PASS  " + name);
		}
		catch (global::System.Exception ex)
		{
			Results.Add(new ValueTuple<string, bool, string>(name, false, ex.Message));
			Console.WriteLine("FAIL  " + name + " — " + ex.Message);
		}
		finally
		{
			Pump();
		}
	}

	private static void Navigate(string navLabel)
	{
		NavItem selectedItem = Enumerable.First<NavItem>(Enumerable.OfType<NavItem>((global::System.Collections.IEnumerable)((ItemsControl)_dashboard.NavList).Items), (Func<NavItem, bool>)((NavItem i) => i.Title == navLabel));
		((Selector)_dashboard.NavList).SelectedItem = selectedItem;
		Pump();
	}

	private static void Shot(FrameworkElement element, string name)
	{
		try
		{
			element.InvalidateVisual();
			element.UpdateLayout();
			var renderFrame = new DispatcherFrame();
			Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Render,
				new Action(() => renderFrame.Continue = false));
			Dispatcher.PushFrame(renderFrame);
			element.UpdateLayout();
			Pump();
			var width = (int)Math.Ceiling(element.ActualWidth);
			var height = (int)Math.Ceiling(element.ActualHeight);
			if (width <= 0 || height <= 0) return;
			var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
			bitmap.Render(element is Window ? (Visual)element : element);
			var stage = new DrawingVisual();
			using (var dc = stage.RenderOpen())
			{
				var window = element as Window;
				var background = (window?.Background as Brush)
					?? Application.Current.TryFindResource("Brush.Background") as Brush
					?? Brushes.Black;
				dc.DrawRectangle(window?.AllowsTransparency == true ? Brushes.Black : background,
					null, new Rect(0, 0, width, height));
				dc.DrawImage(bitmap, new Rect(0, 0, width, height));
			}
			var composed = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
			composed.Render(stage);
			var encoder = new PngBitmapEncoder();
			encoder.Frames.Add(BitmapFrame.Create(composed));
			_shotIndex++;
			var path = Path.Combine(_outputDirectory, $"{_shotIndex:00}-{Slug(name)}.png");
			using (var stream = File.Create(path))
			{
				encoder.Save(stream);
			}
		}
		catch (Exception exception)
		{
			Console.WriteLine($"  (screenshot {name} failed: {exception.Message})");
		}
	}
	private static void Pump()
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Expected O, but got Unknown
		//IL_001e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Expected O, but got Unknown
		DispatcherFrame frame = new DispatcherFrame();
		Dispatcher.CurrentDispatcher.BeginInvoke((DispatcherPriority)2, (global::System.Delegate)(Action)delegate
		{
			frame.Continue = false;
		});
		Dispatcher.PushFrame(frame);
		Thread.Sleep(20);
	}

	private static void Wait(int milliseconds)
	{
		long num = Environment.TickCount64 + milliseconds;
		while (Environment.TickCount64 < num)
		{
			Pump();
		}
	}

	private static void SimulateActiveDesk(TimeSpan span)
	{
		//IL_0005: Unknown result type (might be due to invalid IL or missing references)
		global::System.DateTime now = global::System.DateTime.Now - span;
		int num = (int)(span.TotalSeconds / 10.0);
		for (int i = 0; i < num; i++)
		{
			now = now.AddSeconds(10.0);
			_host.Engine.Tick(new SignalSnapshot
			{
				Now = now,
				HidIdleSeconds = 1.0,
				ScheduleInsight = _host.Schedule,
				FrontmostAppCategory = WorkAppCategory.CodingAndWriting,
				AdaptiveIntervalMultiplier = 1.0
			});
		}
		_host.NotifyStateChanged();
	}

	private static void RunModal(Action open, Func<Window?> find, Action<Window> interact)
	{
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_002b: Expected O, but got Unknown
		Dispatcher.CurrentDispatcher.BeginInvoke((DispatcherPriority)2, (global::System.Delegate)(Action)delegate
		{
			Window val = find.Invoke();
			if (val == null)
			{
				Console.WriteLine("  (modal dialog did not appear)");
			}
			else
			{
				interact.Invoke(val);
			}
		});
		open.Invoke();
		Pump();
	}

	private static AutomationPeer Peer(UIElement element)
	{
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Expected O, but got Unknown
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_0057: Expected O, but got Unknown
		//IL_005a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0061: Expected O, but got Unknown
		//IL_0065: Unknown result type (might be due to invalid IL or missing references)
		//IL_006c: Expected O, but got Unknown
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Expected O, but got Unknown
		//IL_008e: Unknown result type (might be due to invalid IL or missing references)
		AutomationPeer val = UIElementAutomationPeer.CreatePeerForElement(element);
		if (val == null)
		{
			Button val2 = (Button)(object)((element is Button) ? element : null);
			AutomationPeer val7;
			if (val2 == null)
			{
				ToggleButton val3 = (ToggleButton)(object)((element is ToggleButton) ? element : null);
				if (val3 == null)
				{
					Slider val4 = (Slider)(object)((element is Slider) ? element : null);
					if (val4 == null)
					{
						TextBox val5 = (TextBox)(object)((element is TextBox) ? element : null);
						if (val5 == null)
						{
							ComboBox val6 = (ComboBox)(object)((element is ComboBox) ? element : null);
							if (val6 == null)
							{
								throw new InvalidOperationException("No automation peer for " + ((MemberInfo)((object)element).GetType()).Name);
							}
							val7 = (AutomationPeer)new ComboBoxAutomationPeer(val6);
						}
						else
						{
							val7 = (AutomationPeer)new TextBoxAutomationPeer(val5);
						}
					}
					else
					{
						val7 = (AutomationPeer)new SliderAutomationPeer(val4);
					}
				}
				else
				{
					val7 = (AutomationPeer)new ToggleButtonAutomationPeer(val3);
				}
			}
			else
			{
				val7 = (AutomationPeer)new ButtonAutomationPeer(val2);
			}
			val = val7;
		}
		return val;
	}

	private static void Click(Button button)
	{
		//IL_0053: Unknown result type (might be due to invalid IL or missing references)
		object pattern = Peer((UIElement)(object)button).GetPattern((PatternInterface)0);
		IInvokeProvider val = (IInvokeProvider)((pattern is IInvokeProvider) ? pattern : null);
		if (val != null)
		{
			val.Invoke();
			Pump();
			return;
		}
		throw new InvalidOperationException($"Button '{((ContentControl)button).Content}' is not invokable");
	}

	private static void ClickToggle(ToggleButton toggle)
	{
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		object pattern = Peer((UIElement)(object)toggle).GetPattern((PatternInterface)15);
		IToggleProvider val = (IToggleProvider)((pattern is IToggleProvider) ? pattern : null);
		if (val != null)
		{
			val.Toggle();
			return;
		}
		throw new InvalidOperationException("Toggle pattern unavailable");
	}

	private static void SetToggle(ToggleButton toggle, bool on)
	{
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Invalid comparison between Unknown and I4
		//IL_001b: Unknown result type (might be due to invalid IL or missing references)
		object pattern = Peer((UIElement)(object)toggle).GetPattern((PatternInterface)15);
		IToggleProvider val = (IToggleProvider)((pattern is IToggleProvider) ? pattern : null);
		if (val == null)
		{
			throw new InvalidOperationException("Toggle pattern unavailable");
		}
		if ((int)val.ToggleState == 1 != on)
		{
			val.Toggle();
		}
	}

	private static void SetRange(Slider slider, double value)
	{
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		object pattern = Peer((UIElement)(object)slider).GetPattern((PatternInterface)3);
		IRangeValueProvider val = (IRangeValueProvider)((pattern is IRangeValueProvider) ? pattern : null);
		if (val != null)
		{
			val.SetValue(value);
			return;
		}
		throw new InvalidOperationException("RangeValue pattern unavailable");
	}

	[IteratorStateMachine(typeof(FindDescendantsEnumerator35<>))]
	private static global::System.Collections.Generic.IEnumerable<T> FindDescendants<T>(DependencyObject root) where T : DependencyObject
	{
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			T val = (T)(object)((child is T) ? child : null);
			if (val != null)
			{
				yield return val;
			}
			global::System.Collections.Generic.IEnumerator<T> enumerator = FindDescendants<T>(child).GetEnumerator();
			try
			{
				while (((global::System.Collections.IEnumerator)enumerator).MoveNext())
				{
					yield return enumerator.Current;
				}
			}
			finally
			{
				((global::System.IDisposable)enumerator)?.Dispose();
			}
		}
	}

	private static T? ById<T>(DependencyObject? root, string automationId) where T : DependencyObject
	{
		if (root != null)
		{
			return Enumerable.FirstOrDefault<T>(FindDescendants<T>(root), (Func<T, bool>)((T e) => AutomationProperties.GetAutomationId((DependencyObject)(object)e) == automationId));
		}
		return default(T);
	}

	private static T? ByAutomationName<T>(DependencyObject? root, string name) where T : DependencyObject
	{
		if (root != null)
		{
			return Enumerable.FirstOrDefault<T>(FindDescendants<T>(root), (Func<T, bool>)((T e) => AutomationProperties.GetName((DependencyObject)(object)e) == name));
		}
		return default(T);
	}

	private static T? ByContent<T>(DependencyObject? root, string text) where T : FrameworkElement
	{
		if (root != null)
		{
			return Enumerable.FirstOrDefault<T>(FindDescendants<T>(root), (Func<T, bool>)((T e) => ContentText((FrameworkElement)(object)e) == text));
		}
		return default(T);
	}

	private static string? ContentText(FrameworkElement element)
	{
		ContentControl val = (ContentControl)(object)((element is ContentControl) ? element : null);
		if (val != null)
		{
			if (val.Content is string result)
			{
				return result;
			}
			object content = val.Content;
			TextBlock val2 = (TextBlock)((content is TextBlock) ? content : null);
			if (val2 != null)
			{
				return val2.Text;
			}
		}
		return null;
	}

	private static TextBlock? FindTextBlock(DependencyObject? root, string text)
	{
		if (root != null)
		{
			return Enumerable.FirstOrDefault<TextBlock>(FindDescendants<TextBlock>(root), (Func<TextBlock, bool>)((TextBlock t) => t.Text == text));
		}
		return null;
	}

	private static string Slug(string value)
	{
		return new string(Enumerable.ToArray<char>(Enumerable.Select<char, char>((global::System.Collections.Generic.IEnumerable<char>)value.ToLowerInvariant(), (Func<char, char>)((char c) => (!char.IsLetterOrDigit(c)) ? '-' : c)))).Trim('-').Replace("--", "-");
	}
	private static void RunCitySearchScenario()
	{
		Step("City search normalizes diacritics and applies a Vaktija location", delegate
		{
			Navigate("Prayer First");
			var page = (PrayerPage)_dashboard!.PageHost.Content;
			var originalSource = _host.PrayerTimesSource;
			var originalPrayer = _host.Preferences.Prayer.Clone();
			var fixture = new PrayerFixtureHandler();
			var service = new PrayerTimesService(new HttpClient(fixture),
				cacheDirectory: Path.Combine(_outputDirectory, "fixture-prayer-cache"));
			_host.PrayerTimesSource = new PrayerTimesAdapter(service);

			try
			{
				SelectCity(page, "siroki brijeg", "\u0160iroki Brijeg");
				Assert.Equal(PrayerScheduleSource.VaktijaBa, _host.Preferences.Prayer.Source);
				Assert.Equal("\u0160iroki Brijeg", _host.Preferences.Prayer.VaktijaLocationName);
				Assert.Equal(86, _host.Preferences.Prayer.VaktijaLocationId);
				Assert.Equal("Europe/Sarajevo", _host.Preferences.Prayer.TimeZoneIdentifier);
				Assert.Equal("Bosnia and Herzegovina", _host.Preferences.Prayer.CountryName);
				Assert.True(Math.Abs(_host.Preferences.Prayer.Latitude - 43.3833) < 0.001);
				Assert.True(Math.Abs(_host.Preferences.Prayer.Longitude - 17.5833) < 0.001);
				Assert.Contains(page.LocationNameBox.Text, "\u0160iroki Brijeg");
				Assert.Contains(page.StatusText.Text, "\u0160iroki Brijeg");
				Wait(500);
				Assert.NotNull(_host.PrayerToday, "prayer schedule should refresh after selecting a city");
				Assert.Contains(_host.PrayerToday!.LocationLabel, "\u0160iroki Brijeg");
				Shot(_dashboard!, "prayer-location-selected");

				SelectCity(page, "zepce", "\u017Dep\u010De");
				Assert.Equal("\u017Dep\u010De", _host.Preferences.Prayer.VaktijaLocationName);
				Assert.Equal(105, _host.Preferences.Prayer.VaktijaLocationId);

				SelectCity(page, "bihac", "Biha\u0107");
				Assert.Equal("Biha\u0107", _host.Preferences.Prayer.VaktijaLocationName);
				Assert.Equal(2, _host.Preferences.Prayer.VaktijaLocationId);
			}
			finally
			{
				_host.Preferences.Prayer = originalPrayer;
				_host.PrayerTimesSource = originalSource;
				_host.ApplyPreferences(_host.Preferences);
			}
		});
	}

	private static void SelectCity(PrayerPage page, string query, string expectedTitle)
	{
		Window? dialog = null;
		RunModal(() => Click(ByContent<Button>(page, "Find\u2026")!),
			() => Application.Current.Windows.OfType<LocationSearchWindow>().FirstOrDefault(),
			delegate(Window w)
			{
				dialog = w;
				var search = (LocationSearchWindow)w;
				search.QueryBox.Text = query;
				Click(search.SearchButton);
				for (var attempt = 0; attempt < 40 && search.ResultList.Items.Count == 0; attempt++)
				{
					Pump();
				}

				var match = search.ResultList.Items.OfType<LocationOption>()
					.FirstOrDefault(option => option.Title == expectedTitle);
				Assert.NotNull(match, "no result for query");
				search.ResultList.SelectedItem = match;
				Pump();
				Assert.Contains(search.SelectedText.Text, expectedTitle);
				Shot(search, "prayer-location-search");
				Click(search.UseButton);
			});
		Assert.NotNull(dialog, "location dialog should have opened");
		Pump();
	}

	private sealed class PrayerFixtureHandler : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			var url = request.RequestUri?.ToString() ?? string.Empty;
			string body;
			if (url.Contains("/lokacije", StringComparison.OrdinalIgnoreCase))
			{
				body = JsonSerializer.Serialize(VaktijaBaProvider.FallbackLocations.Select(location => location.Name));
			}
			else if (url.Contains("api.vaktija.eu/v4/locations", StringComparison.OrdinalIgnoreCase))
			{
				body = "{\"data\":[" +
					   "{\"id\":132,\"name\":\"Sarajevo\",\"slug\":\"sarajevo\",\"latitude\":43.8563,\"longitude\":18.4131,\"country\":{\"code\":\"BA\",\"name\":\"Bosnia & Herzegovina\"}}," +
					   "{\"id\":133,\"name\":\"\u0160iroki Brijeg\",\"slug\":\"siroki-brijeg\",\"latitude\":43.38,\"longitude\":17.59,\"country\":{\"code\":\"BA\",\"name\":\"Bosnia & Herzegovina\"}}," +
					   "{\"id\":134,\"name\":\"\u017Dep\u010De\",\"slug\":\"zepce\",\"latitude\":44.43,\"longitude\":18.04,\"country\":{\"code\":\"BA\",\"name\":\"Bosnia & Herzegovina\"}}]}";
			}
			else if (url.Contains("geocoding-api.open-meteo.com", StringComparison.OrdinalIgnoreCase))
			{
				body = "{\"results\":[{\"id\":1,\"name\":\"Biha\u0107\",\"country\":\"Bosnia and Herzegovina\",\"latitude\":44.8167,\"longitude\":15.8708,\"timezone\":\"Europe/Sarajevo\"}]}";
			}
			else if (url.Contains("/vaktija/v1/", StringComparison.OrdinalIgnoreCase))
			{
				body = "{\"lokacija\":\"\u0160iroki Brijeg\",\"dan\":[],\"vakat\":[\"05:00\",\"06:00\",\"12:00\",\"15:00\",\"18:00\",\"19:00\"]}";
			}
			else
			{
				body = "{}";
			}

			return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
			{
				Content = new StringContent(body, Encoding.UTF8, "application/json"),
			});
		}
	}
}

/// <summary>Minimal assertions for the UI harness.</summary>
internal static class Assert
{
    public static void True(bool condition, string message = "expected true")
    {
        if (!condition) throw new Exception(message);
    }

    public static void False(bool condition, string message = "expected false")
    {
        if (condition) throw new Exception(message);
    }

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new Exception(message ?? $"expected <{expected}> but was <{actual}>");
        }
    }

    public static void NotNull(object? value, string message = "expected a value")
    {
        if (value is null) throw new Exception(message);
    }

    public static void Contains(string haystack, string needle)
    {
        if (!haystack.Contains(needle, StringComparison.Ordinal))
        {
            throw new Exception($"expected <{haystack}> to contain <{needle}>");
        }
    }
}
