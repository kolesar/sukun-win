using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Sukun.Setup
{
    internal static class Program
    {
        internal const string AppVersion = "1.0.0";

        [STAThread]
        private static int Main(string[] args)
        {
            var options = SetupOptions.Parse(args);
            if (options.ShowHelp)
            {
                return 0;
            }

            if (options.Silent)
            {
                return SilentRun(options);
            }

            // WPF is only needed for the wizard. Silent installs avoid loading any XAML.
            var application = new Application();
            application.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            ThemeResources.Load(application);

            var controller = new SetupController(options);
            if (!string.IsNullOrEmpty(options.Screenshot))
            {
                controller.ShowPage(options.Page);
                controller.Render(options.Screenshot);
                return 0;
            }
            application.Run(controller.Window);
            return 0;
        }

        private static int SilentRun(SetupOptions options)
        {
            Program.Log("silent start dir=" + options.InstallDirectory + " uninstall=" + options.Uninstall);
            try
            {
                if (options.Uninstall)
                {
                    InstallerEngine.Uninstall(options.InstallDirectory, options.KeepData, null, null);
                }
                else
                {
                    InstallerEngine.Install(options.InstallDirectory, options.DesktopShortcut, options.CreateShortcuts, null, null);
                }
                Program.Log("silent success");
                return 0;
            }
            catch (Exception ex)
            {
                Log(ex.ToString());
                return 1;
            }
        }

        internal static void Log(string message)
        {
            try
            {
                var path = Environment.GetEnvironmentVariable("SUKUN_SETUP_LOG");
                if (string.IsNullOrEmpty(path))
                {
                    path = Path.Combine(Path.GetTempPath(), "SukunSetup.log");
                }
                File.AppendAllText(path, DateTime.Now.ToString("s") + " " + message + Environment.NewLine);
            }
            catch
            {
            }
        }
    }

    internal sealed class SetupOptions
    {
        public bool Silent { get; set; }
        public bool Uninstall { get; set; }
        public bool DesktopShortcut { get; set; }
        public bool LaunchAfter { get; set; }
        public bool KeepData { get; set; }
        public bool ShowHelp { get; set; }
        public string InstallDirectory { get; set; }
        public string Screenshot { get; set; }
        public string Page { get; set; }
        public string Language { get; set; }
        public bool CreateShortcuts { get; set; }

        public static SetupOptions Parse(string[] args)
        {
            var options = new SetupOptions();
            options.DesktopShortcut = true;
            options.KeepData = true;
            options.CreateShortcuts = true;
            options.Page = "welcome";
            options.InstallDirectory = InstallerEngine.DefaultInstallDirectory;

            for (var i = 0; i < args.Length; i++)
            {
                var argument = args[i];
                switch (argument.ToLowerInvariant())
                {
                    case "--silent":
                    case "/s":
                        options.Silent = true;
                        break;
                    case "--uninstall":
                        options.Uninstall = true;
                        break;
                    case "--no-shortcuts":
                        options.CreateShortcuts = false;
                        break;
                    case "--no-desktop":
                        options.DesktopShortcut = false;
                        break;
                    case "--no-launch":
                        options.LaunchAfter = false;
                        break;
                    case "--launch":
                        options.LaunchAfter = true;
                        break;
                    case "--keep-data":
                        options.KeepData = true;
                        break;
                    case "--remove-data":
                        options.KeepData = false;
                        break;
                    case "--help":
                    case "/?":
                        options.ShowHelp = true;
                        break;
                    case "--screenshot":
                        if (i + 1 < args.Length) options.Screenshot = args[++i];
                        break;
                    case "--page":
                        if (i + 1 < args.Length) options.Page = args[++i];
                        break;
                    case "--lang":
                        if (i + 1 < args.Length) options.Language = args[++i];
                        break;
                    case "--dir":
                    case "/dir":
                        if (i + 1 < args.Length)
                        {
                            options.InstallDirectory = args[++i];
                        }
                        break;
                    default:
                        if (argument.StartsWith("--dir=", StringComparison.OrdinalIgnoreCase))
                        {
                            options.InstallDirectory = argument.Substring(6);
                        }
                        break;
                }
            }

            options.InstallDirectory = Path.GetFullPath(
                Environment.ExpandEnvironmentVariables(options.InstallDirectory));
            return options;
        }
    }

    internal static class SetupResources
    {
        public static Stream Open(string name)
        {
            var fullName = "Sukun.Setup." + name;
            var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(fullName);
            if (stream == null)
            {
                throw new InvalidOperationException("Missing setup resource: " + fullName);
            }
            return stream;
        }

        public static string ReadText(string name)
        {
            using (var stream = Open(name))
            using (var reader = new StreamReader(stream, Encoding.UTF8, true))
            {
                return reader.ReadToEnd();
            }
        }

        public static BitmapFrame LoadImage(string name)
        {
            using (var stream = Open(name))
            {
                return BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            }
        }
    }

    internal sealed class LanguageOption
    {
        public string Code { get; private set; }
        public string Label { get; private set; }
        public bool RightToLeft { get; private set; }

        public LanguageOption(string code, string label, bool rightToLeft)
        {
            Code = code;
            Label = label;
            RightToLeft = rightToLeft;
        }

        public override string ToString()
        {
            return Label;
        }
    }

    internal static class SetupLanguages
    {
        public static readonly LanguageOption[] All =
        {
            new LanguageOption("en", "English", false),
            new LanguageOption("bs", "Bosanski", false),
            new LanguageOption("de", "Deutsch", false),
            new LanguageOption("sl", "Slovenščina", false),
            new LanguageOption("mk", "Македонски", false),
            new LanguageOption("sq", "Shqip", false),
            new LanguageOption("ar", "العربية", true),
            new LanguageOption("ur", "اردو", true),
            new LanguageOption("tr", "Türkçe", false),
            new LanguageOption("fr", "Français", false),
        };

        public static LanguageOption Find(string code)
        {
            for (var i = 0; i < All.Length; i++)
            {
                if (string.Equals(All[i].Code, code, StringComparison.OrdinalIgnoreCase))
                {
                    return All[i];
                }
            }
            return null;
        }

        public static LanguageOption ForSystem()
        {
            var code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            var match = Find(code);
            return match ?? All[0];
        }
    }

    internal static class ThemeResources
    {
        private static bool _loaded;

        public static void Load(Application application)
        {
            if (_loaded)
            {
                return;
            }
            _loaded = true;

            var paletteName = SystemParameters.HighContrast
                ? "Palette.HighContrast.xaml"
                : (IsDarkTheme() ? "Palette.Dark.xaml" : "Palette.Light.xaml");

            var palette = (ResourceDictionary)XamlReader.Parse(SetupResources.ReadText(paletteName));
            var styles = (ResourceDictionary)XamlReader.Parse(SetupResources.ReadText("Styles.xaml"));
            application.Resources.MergedDictionaries.Add(palette);
            application.Resources.MergedDictionaries.Add(styles);
        }

        private static bool IsDarkTheme()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        var raw = key.GetValue("AppsUseLightTheme");
                        if (raw != null)
                        {
                            return Convert.ToInt32(raw) == 0;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }
    }

    internal sealed class SetupController
    {
        private readonly SetupOptions _options;
        private readonly Window _window;
        private readonly Dictionary<string, Dictionary<string, string>> _catalogs =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        private LanguageOption _language;
        private string _page = "welcome";
        private bool _installed;
        private string _installedVersion;
        private string _installDirectory;
        private bool _busy;
        private bool _loading;
        private bool _launched;
        private bool _removed;

        private TextBlock _headerSubtitle;
        private TextBlock _languageLabel;
        private ComboBox _languageCombo;
        private TextBlock _welcomeHeading;
        private TextBlock _welcomeBody;
        private Border _installedPanel;
        private TextBlock _installedHeading;
        private TextBlock _installedBody;
        private TextBlock _perUserNote;
        private TextBlock _licenseNote;
        private TextBlock _optionsHeading;
        private TextBlock _optionsBody;
        private TextBlock _installPathLabel;
        private TextBox _installPathBox;
        private Button _browseButton;
        private CheckBox _desktopCheck;
        private CheckBox _launchCheck;
        private TextBlock _optionsPerUserNote;
        private TextBlock _progressHeading;
        private TextBlock _progressBody;
        private ProgressBar _progressBar;
        private TextBlock _progressStatus;
        private TextBlock _progressPercent;
        private TextBlock _doneHeading;
        private TextBlock _doneBody;
        private TextBlock _doneLicenseNote;
        private TextBlock _doneTipTitle;
        private TextBlock _doneTipBody;
        private TextBlock _removeHeading;
        private TextBlock _removeBody;
        private CheckBox _keepDataCheck;
        private TextBlock _removeDataWarning;
        private TextBlock _errorText;
        private Button _backButton;
        private Button _secondaryButton;
        private Button _cancelButton;
        private Button _primaryButton;
        private StackPanel _pageWelcome;
        private StackPanel _pageOptions;
        private StackPanel _pageProgress;
        private StackPanel _pageDone;
        private StackPanel _pageRemove;

        public Window Window
        {
            get { return _window; }
        }

        public SetupController(SetupOptions options)
        {
            _options = options;
            _installDirectory = options.InstallDirectory;
            _language = SetupLanguages.ForSystem();
            if (!string.IsNullOrEmpty(options.Language))
            {
                var requested = SetupLanguages.Find(options.Language);
                if (requested != null) _language = requested;
            }

            _window = (Window)XamlReader.Parse(SetupResources.ReadText("SetupWindow.xaml"));
            _window.Icon = SetupResources.LoadImage("sukun.ico");
            _window.SourceInitialized += OnSourceInitialized;
            _window.Closed += OnClosed;

            _pageWelcome = Find<StackPanel>("PageWelcome");
            _pageOptions = Find<StackPanel>("PageOptions");
            _pageProgress = Find<StackPanel>("PageProgress");
            _pageDone = Find<StackPanel>("PageDone");
            _pageRemove = Find<StackPanel>("PageRemove");

            _headerSubtitle = Find<TextBlock>("HeaderSubtitle");
            _languageLabel = Find<TextBlock>("LanguageLabel");
            _languageCombo = Find<ComboBox>("LanguageCombo");
            _welcomeHeading = Find<TextBlock>("WelcomeHeading");
            _welcomeBody = Find<TextBlock>("WelcomeBody");
            _installedPanel = Find<Border>("InstalledPanel");
            _installedHeading = Find<TextBlock>("InstalledHeading");
            _installedBody = Find<TextBlock>("InstalledBody");
            _perUserNote = Find<TextBlock>("PerUserNote");
            _licenseNote = Find<TextBlock>("LicenseNote");
            _optionsHeading = Find<TextBlock>("OptionsHeading");
            _optionsBody = Find<TextBlock>("OptionsBody");
            _installPathLabel = Find<TextBlock>("InstallPathLabel");
            _installPathBox = Find<TextBox>("InstallPathBox");
            _browseButton = Find<Button>("BrowseButton");
            _desktopCheck = Find<CheckBox>("DesktopCheck");
            _launchCheck = Find<CheckBox>("LaunchCheck");
            _optionsPerUserNote = Find<TextBlock>("OptionsPerUserNote");
            _progressHeading = Find<TextBlock>("ProgressHeading");
            _progressBody = Find<TextBlock>("ProgressBody");
            _progressBar = Find<ProgressBar>("ProgressBar");
            _progressStatus = Find<TextBlock>("ProgressStatus");
            _progressPercent = Find<TextBlock>("ProgressPercent");
            _doneHeading = Find<TextBlock>("DoneHeading");
            _doneBody = Find<TextBlock>("DoneBody");
            _doneLicenseNote = Find<TextBlock>("DoneLicenseNote");
            _doneTipTitle = Find<TextBlock>("DoneTipTitle");
            _doneTipBody = Find<TextBlock>("DoneTipBody");
            _removeHeading = Find<TextBlock>("RemoveHeading");
            _removeBody = Find<TextBlock>("RemoveBody");
            _keepDataCheck = Find<CheckBox>("KeepDataCheck");
            _removeDataWarning = Find<TextBlock>("RemoveDataWarning");
            _errorText = Find<TextBlock>("ErrorText");
            _backButton = Find<Button>("BackButton");
            _secondaryButton = Find<Button>("SecondaryButton");
            _cancelButton = Find<Button>("CancelButton");
            _primaryButton = Find<Button>("PrimaryButton");

            var logo = Find<Image>("LogoImage");
            logo.Source = SetupResources.LoadImage("sukun-mark.png");

            _languageCombo.SelectionChanged += OnLanguageChanged;
            _browseButton.Click += OnBrowseClick;
            _primaryButton.Click += OnPrimaryClick;
            _secondaryButton.Click += OnSecondaryClick;
            _backButton.Click += OnBackClick;
            _cancelButton.Click += OnCancelClick;

            _loading = true;
            foreach (var language in SetupLanguages.All)
            {
                _languageCombo.Items.Add(language);
            }
            _languageCombo.SelectedItem = _language;
            _loading = false;

            _desktopCheck.IsChecked = true;
            _launchCheck.IsChecked = true;
            _keepDataCheck.IsChecked = true;
            _installPathBox.Text = _installDirectory;

            DetectInstallation();
            ApplyLanguage();
            ShowPage("welcome");
        }

        private T Find<T>(string name) where T : class
        {
            var value = _window.FindName(name) as T;
            if (value == null)
            {
                throw new InvalidOperationException("Setup control missing: " + name);
            }
            return value;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            var handle = new WindowInteropHelper(_window).Handle;
            if (handle != IntPtr.Zero && ThemeResourcesExtensions.IsDarkForWindow())
            {
                var enabled = 1;
                NativeMethods.DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int));
            }
        }

        private void OnClosed(object sender, EventArgs e)
        {
            if (!_busy)
            {
                Application.Current.Shutdown();
            }
        }

        private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading)
            {
                return;
            }
            var selected = _languageCombo.SelectedItem as LanguageOption;
            if (selected == null || selected == _language)
            {
                return;
            }
            _language = selected;
            ApplyLanguage();
        }

        private void OnBrowseClick(object sender, RoutedEventArgs e)
        {
            using (var dialog = new Forms.FolderBrowserDialog())
            {
                dialog.Description = T("setup.installPath");
                dialog.SelectedPath = Directory.Exists(_installPathBox.Text)
                    ? _installPathBox.Text
                    : InstallerEngine.DefaultInstallDirectory;
                if (dialog.ShowDialog() == Forms.DialogResult.OK)
                {
                    _installPathBox.Text = dialog.SelectedPath;
                }
            }
        }

        private void OnPrimaryClick(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                return;
            }

            switch (_page)
            {
                case "welcome":
                    ShowPage("options");
                    break;
                case "options":
                    BeginInstall();
                    break;
                case "done":
                    if (!_removed)
                    {
                        LaunchInstalled();
                    }
                    CloseWindow();
                    break;
                case "remove":
                    BeginUninstall();
                    break;
            }
        }

        private void OnSecondaryClick(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                return;
            }
            if (_page == "welcome" && _installed)
            {
                ShowPage("remove");
            }
        }

        private void OnBackClick(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                return;
            }
            if (_page == "options" || _page == "remove")
            {
                ShowPage("welcome");
            }
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                return;
            }
            if (_page == "remove" || _page == "options")
            {
                ShowPage("welcome");
                return;
            }
            CloseWindow();
        }

        public void Render(string path)
        {
            _busy = true;
            _window.ShowInTaskbar = false;
            _window.WindowStartupLocation = WindowStartupLocation.Manual;
            _window.Left = -6000;
            _window.Top = -6000;
            _window.Show();
            _window.UpdateLayout();

            var width = Math.Max(1, (int)Math.Ceiling(_window.ActualWidth));
            var height = Math.Max(1, (int)Math.Ceiling(_window.ActualHeight));
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(_window);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(path))
            {
                encoder.Save(stream);
            }
            _window.Close();
        }
        private void CloseWindow()
        {
            _window.Close();
            Application.Current.Shutdown();
        }

        private void ApplyLanguage()
        {
            var language = _language;
            var dictionary = LoadCatalog(language.Code);
            _catalogs[language.Code] = dictionary;

            _window.FlowDirection = language.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            var font = language.Code == "ur"
                ? new FontFamily("Urdu Typesetting, Nirmala UI, Segoe UI")
                : new FontFamily("Segoe UI Variable Text, Segoe UI");
            Application.Current.Resources["Font.UI"] = font;
            Application.Current.Resources["Font.Display"] =
                new FontFamily(language.Code == "ur" ? "Urdu Typesetting, Nirmala UI, Segoe UI Semibold, Segoe UI" : "Segoe UI Variable Display, Segoe UI Semibold, Segoe UI");
            _window.FontFamily = font;
            _window.Title = T("setup.windowTitle");

            _headerSubtitle.Text = T("setup.version", Program.AppVersion);
            _languageLabel.Text = T("onboarding.languageLabel");
            _welcomeHeading.Text = T("setup.welcomeHeading");
            _welcomeBody.Text = T("setup.welcomeBody");
            _installedHeading.Text = T("setup.installedHeading");
            _installedBody.Text = InstalledSummary();
            _perUserNote.Text = T("setup.perUserNote");
            _licenseNote.Text = T("setup.licenseNote");
            _optionsHeading.Text = T("setup.optionsHeading");
            _optionsBody.Text = T("setup.optionsBody");
            _installPathLabel.Text = T("setup.installPath");
            _browseButton.Content = T("setup.browse");
            _desktopCheck.Content = T("setup.desktopShortcut");
            _launchCheck.Content = T("setup.launchAfter");
            _optionsPerUserNote.Text = T("setup.perUserNote");
            _progressHeading.Text = T("setup.installingHeading");
            _progressBody.Text = T("setup.installingBody");
            _progressStatus.Text = T("setup.preparing");
            _progressPercent.Text = "0%";
            _doneHeading.Text = T("setup.doneHeading");
            _doneBody.Text = T("setup.doneBody");
            _doneLicenseNote.Text = T("setup.licenseNote");
            _doneTipTitle.Text = T("onboarding.goodToKnow");
            _doneTipBody.Text = T("onboarding.shortcutHint");
            _removeHeading.Text = T("setup.removeHeading");
            _removeBody.Text = T("setup.removeBody");
            _keepDataCheck.Content = T("setup.keepData");
            _removeDataWarning.Text = T("setup.removeDataWarning");
            _errorText.Text = string.Empty;
            _errorText.Visibility = Visibility.Collapsed;
            _installedPanel.Visibility = _installed ? Visibility.Visible : Visibility.Collapsed;

            UpdateButtons();
        }

        private void UpdateButtons()
        {
            _backButton.Content = T("setup.back");
            _cancelButton.Content = T("setup.cancel");
            _secondaryButton.Content = T("setup.uninstall");
            _primaryButton.Content = T("setup.install");
            _primaryButton.Style = (Style)_window.FindResource("Button.Primary");

            switch (_page)
            {
                case "welcome":
                    _backButton.Visibility = Visibility.Collapsed;
                    _secondaryButton.Visibility = _installed ? Visibility.Visible : Visibility.Collapsed;
                    _cancelButton.Visibility = Visibility.Visible;
                    _primaryButton.Content = _installed ? T("setup.reinstall") : T("setup.install");
                    break;
                case "options":
                    _backButton.Visibility = Visibility.Visible;
                    _secondaryButton.Visibility = Visibility.Collapsed;
                    _cancelButton.Visibility = Visibility.Visible;
                    _primaryButton.Content = T("setup.install");
                    break;
                case "progress":
                    _backButton.Visibility = Visibility.Collapsed;
                    _secondaryButton.Visibility = Visibility.Collapsed;
                    _cancelButton.Visibility = Visibility.Collapsed;
                    _primaryButton.Visibility = Visibility.Collapsed;
                    break;
                case "done":
                    _backButton.Visibility = Visibility.Collapsed;
                    _secondaryButton.Visibility = Visibility.Collapsed;
                    _cancelButton.Visibility = Visibility.Visible;
                    _cancelButton.Content = T("setup.close");
                    _primaryButton.Visibility = Visibility.Visible;
                    _primaryButton.Content = _removed ? T("setup.close") : T("setup.openNow");
                    break;
                case "remove":
                    _backButton.Visibility = Visibility.Collapsed;
                    _secondaryButton.Visibility = Visibility.Collapsed;
                    _cancelButton.Visibility = Visibility.Visible;
                    _cancelButton.Content = T("setup.back");
                    _primaryButton.Visibility = Visibility.Visible;
                    _primaryButton.Content = T("setup.uninstall");
                    _primaryButton.Style = (Style)_window.FindResource("Button.Danger");
                    break;
            }
            if (_page != "progress")
            {
                _primaryButton.Visibility = Visibility.Visible;
            }
        }

        public void ShowPage(string page)
        {
            _page = page;
            _pageWelcome.Visibility = page == "welcome" ? Visibility.Visible : Visibility.Collapsed;
            _pageOptions.Visibility = page == "options" ? Visibility.Visible : Visibility.Collapsed;
            _pageProgress.Visibility = page == "progress" ? Visibility.Visible : Visibility.Collapsed;
            _pageDone.Visibility = page == "done" ? Visibility.Visible : Visibility.Collapsed;
            _pageRemove.Visibility = page == "remove" ? Visibility.Visible : Visibility.Collapsed;
            _errorText.Visibility = Visibility.Collapsed;
            UpdateButtons();
        }

        private void BeginInstall()
        {
            var path = _installPathBox.Text.Trim();
            if (path.Length == 0)
            {
                ShowError(T("setup.errorBody", T("setup.installPath")));
                return;
            }

            try
            {
                _installDirectory = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));
            }
            catch (Exception ex)
            {
                ShowError(T("setup.errorBody", ex.Message));
                return;
            }

            _busy = true;
            _progressBar.Value = 0;
            _progressPercent.Text = "0%";
            _progressStatus.Text = T("setup.preparing");
            ShowPage("progress");
            _primaryButton.Visibility = Visibility.Collapsed;

            var progress = new Progress<InstallProgress>(OnProgress);
            var createDesktopShortcut = _desktopCheck.IsChecked == true;
            RunOnSta(
                delegate
                {
                    InstallerEngine.Install(_installDirectory, createDesktopShortcut, true, progress,
                        delegate(string key, string value) { return T(key, value); });
                },
                delegate(Exception error)
                {
                    _busy = false;
                    if (error != null)
                    {
                        ShowPage("options");
                        ShowError(T("setup.errorBody", error.GetBaseException().Message));
                        return;
                    }
                    _installed = true;
                    _installedVersion = Program.AppVersion;
                    _installedPanel.Visibility = Visibility.Visible;
                    _installedBody.Text = InstalledSummary();
                    _removed = false;
                    ShowPage("done");
                    if (_launchCheck.IsChecked == true)
                    {
                        LaunchInstalled();
                    }
                });
        }
        private void BeginUninstall()
        {
            _busy = true;
            _progressBar.Value = 0;
            _progressPercent.Text = "0%";
            _progressStatus.Text = T("setup.removingHeading");
            ShowPage("progress");
            _primaryButton.Visibility = Visibility.Collapsed;

            var keepData = _keepDataCheck.IsChecked == true;
            var progress = new Progress<InstallProgress>(OnProgress);
            RunOnSta(
                delegate
                {
                    InstallerEngine.Uninstall(_installDirectory, keepData, progress,
                        delegate(string key, string value) { return T(key, value); });
                },
                delegate(Exception error)
                {
                    _busy = false;
                    if (error != null)
                    {
                        ShowPage("welcome");
                        ShowError(T("setup.errorBody", error.GetBaseException().Message));
                        return;
                    }
                    _installed = false;
                    _removed = true;
                    _installedPanel.Visibility = Visibility.Collapsed;
                    _doneHeading.Text = T("setup.removedHeading");
                    _doneBody.Text = T("setup.removedBody");
                    _doneLicenseNote.Text = T("setup.licenseNote");
            _doneTipTitle.Text = T("onboarding.goodToKnow");
            _doneTipBody.Text = T("onboarding.shortcutHint");
                    ShowPage("done");
                });
        }

        private void RunOnSta(Action action, Action<Exception> completed)
        {
            var thread = new Thread(delegate()
            {
                Exception error = null;
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                _window.Dispatcher.BeginInvoke(new Action(delegate { completed(error); }));
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
        }
        private void OnProgress(InstallProgress progress)
        {
            _progressBar.Value = Math.Max(0, Math.Min(100, progress.Percent));
            _progressPercent.Text = progress.Percent + "%";
            if (!string.IsNullOrEmpty(progress.Message))
            {
                _progressStatus.Text = progress.Message;
            }
        }

        private void ShowError(string message)
        {
            _errorText.Text = message;
            _errorText.Visibility = Visibility.Visible;
        }

        private void LaunchInstalled()
        {
            try
            {
                if (_launched) return;
                var exe = Path.Combine(_installDirectory, "Sukun.exe");
                if (File.Exists(exe))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = exe,
                        UseShellExecute = true
                    });
                    _launched = true;
                }
            }
            catch
            {
            }
        }

        private void DetectInstallation()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Sukun"))
                {
                    if (key != null)
                    {
                        _installed = true;
                        _installedVersion = Convert.ToString(key.GetValue("DisplayVersion"));
                        var location = Convert.ToString(key.GetValue("InstallLocation"));
                        if (!string.IsNullOrEmpty(location))
                        {
                            _installDirectory = location;
                            _installPathBox.Text = location;
                        }
                    }
                }
            }
            catch
            {
            }

            if (!_installed && File.Exists(Path.Combine(_installDirectory, "Sukun.exe")))
            {
                _installed = true;
                _installedVersion = Program.AppVersion;
            }
        }

        private string InstalledSummary()
        {
            var version = string.IsNullOrEmpty(_installedVersion) ? Program.AppVersion : _installedVersion;
            return T("setup.installedBody", version, _installDirectory);
        }

        private Dictionary<string, string> LoadCatalog(string code)
        {
            if (_catalogs.ContainsKey(code))
            {
                return _catalogs[code];
            }

            Dictionary<string, string> catalog;
            try
            {
                var json = SetupResources.ReadText("strings." + code + ".json");
                var serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = 8 * 1024 * 1024;
                catalog = serializer.Deserialize<Dictionary<string, string>>(json);
            }
            catch
            {
                catalog = new Dictionary<string, string>(StringComparer.Ordinal);
            }

            _catalogs[code] = catalog;
            return catalog;
        }
        private string T(string key, params object[] args)
        {
            var value = Translate(key);
            if (args != null && args.Length > 0)
            {
                try
                {
                    return string.Format(CultureInfo.CurrentCulture, value, args);
                }
                catch (FormatException)
                {
                    return value;
                }
            }
            return value;
        }

        private string Translate(string key)
        {
            Dictionary<string, string> current;
            if (_catalogs.ContainsKey(_language.Code))
            {
                current = _catalogs[_language.Code];
                string localized;
                if (current.TryGetValue(key, out localized) && !string.IsNullOrEmpty(localized))
                {
                    return localized;
                }
            }

            Dictionary<string, string> english;
            if (_catalogs.ContainsKey("en"))
            {
                english = _catalogs["en"];
                string fallback;
                if (english.TryGetValue(key, out fallback) && !string.IsNullOrEmpty(fallback))
                {
                    return fallback;
                }
            }

            return key;
        }
    }
    internal sealed class InstallProgress
    {
        public int Percent { get; private set; }
        public string Message { get; private set; }

        public InstallProgress(int percent, string message)
        {
            Percent = percent;
            Message = message;
        }
    }

    internal static class InstallerEngine
    {
        public const string PayloadResource = "payload.zip";
        public const string ShortcutName = "Sukun";

        public static string DefaultInstallDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs",
                    "Sukun");
            }
        }

        public static string RegisteredInstallDirectory()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Sukun"))
                {
                    var location = key == null ? null : Convert.ToString(key.GetValue("InstallLocation"));
                    if (!string.IsNullOrEmpty(location)) return location;
                }
            }
            catch
            {
            }
            return null;
        }

        public static string DataDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Sukun");
            }
        }

        public static void Install(string directory, bool desktopShortcut, bool createShortcuts,
            IProgress<InstallProgress> progress, Func<string, string, string> translate)
        {
            Action<int, string> report = delegate(int percent, string message)
            {
                if (progress != null)
                {
                    progress.Report(new InstallProgress(percent, message));
                }
            };
            Func<string, string> text = delegate(string key)
            {
                return translate == null ? key : translate(key, null);
            };

            report(2, text("setup.preparing"));
            StopSukun();

            if (File.Exists(Path.Combine(directory, "Sukun.exe")))
            {
                TryDeleteDirectory(directory);
            }
            Directory.CreateDirectory(directory);

            using (var stream = SetupResources.Open(PayloadResource))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                var entries = archive.Entries.Where(entry => !string.IsNullOrEmpty(entry.Name)).ToList();
                var total = Math.Max(1, entries.Count);
                for (var i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    var destination = Path.GetFullPath(Path.Combine(directory, entry.FullName));
                    if (!destination.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("Invalid payload entry: " + entry.FullName);
                    }
                    var parent = Path.GetDirectoryName(destination);
                    if (!string.IsNullOrEmpty(parent))
                    {
                        Directory.CreateDirectory(parent);
                    }
                    using (var source = entry.Open())
                    using (var target = File.Create(destination))
                    {
                        source.CopyTo(target);
                    }
                    report(5 + (int)(70.0 * (i + 1) / total), text("setup.copying"));
                }
            }

            if (createShortcuts)
            {
                report(80, text("setup.shortcuts"));
                Program.Log("creating shortcuts");
                CreateShortcuts(directory, desktopShortcut);
                Program.Log("shortcuts done");
            }

            report(90, text("setup.registering"));
            Program.Log("writing uninstall script");
            WriteUninstallScript(directory);
            Program.Log("registering uninstall");
            RegisterUninstall(directory);
            Program.Log("registered");

            report(100, text("setup.finishing"));
        }

        public static void Uninstall(string directory, bool keepData,
            IProgress<InstallProgress> progress, Func<string, string, string> translate)
        {
            Action<int, string> report = delegate(int percent, string message)
            {
                if (progress != null)
                {
                    progress.Report(new InstallProgress(percent, message));
                }
            };
            Func<string, string> text = delegate(string key)
            {
                return translate == null ? key : translate(key, null);
            };

            report(5, text("setup.removingHeading"));
            StopSukun();
            report(30, text("setup.shortcuts"));
            RemoveShortcuts();
            report(55, text("setup.registering"));
            RemoveUninstallEntry();
            report(70, text("setup.removingHeading"));
            TryDeleteDirectory(directory);
            if (!keepData)
            {
                TryDeleteDirectory(DataDirectory);
            }
            report(100, text("setup.removingBody"));
        }

        private static void CreateShortcuts(string directory, bool desktopShortcut)
        {
            var exe = Path.Combine(directory, "Sukun.exe");
            var startMenu = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Windows\Start Menu\Programs");
            Directory.CreateDirectory(startMenu);
            CreateShortcut(Path.Combine(startMenu, ShortcutName + ".lnk"), exe);

            if (desktopShortcut)
            {
                var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                CreateShortcut(Path.Combine(desktop, ShortcutName + ".lnk"), exe);
            }
        }

        private static void CreateShortcut(string path, string target)
        {
            object shell = null;
            object shortcut = null;
            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                {
                    return;
                }
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell,
                    new object[] { path });
                var shortcutType = shortcut.GetType();
                shortcutType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { target });
                shortcutType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut,
                    new object[] { target + ",0" });
                shortcutType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut,
                    new object[] { "Sukun — calm, evidence-based breaks" });
                shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            catch (Exception ex)
            {
                Program.Log("shortcut failed: " + path + " -> " + ex.GetBaseException().Message);
            }
            finally
            {
                if (shortcut != null) Marshal.ReleaseComObject(shortcut);
                if (shell != null) Marshal.ReleaseComObject(shell);
            }
        }

        private static void RemoveShortcuts()
        {
            var startMenu = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                @"Microsoft\Windows\Start Menu\Programs",
                ShortcutName + ".lnk");
            var desktop = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                ShortcutName + ".lnk");
            TryDeleteFile(startMenu);
            TryDeleteFile(desktop);
        }

        private static void RegisterUninstall(string directory)
        {
            try
            {
            using (var key = Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Sukun"))
            {
                if (key == null)
                {
                    return;
                }
                key.SetValue("DisplayName", "Sukun");
                key.SetValue("DisplayVersion", Program.AppVersion);
                key.SetValue("Publisher", "Sukun");
                key.SetValue("InstallLocation", directory);
                key.SetValue("DisplayIcon", Path.Combine(directory, "Sukun.exe") + ",0");
                key.SetValue("UninstallString",
                    "powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"" +
                    Path.Combine(directory, "uninstall.ps1") + "\"");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            }
            catch (Exception ex)
            {
                Program.Log("uninstall registration failed: " + ex.GetBaseException().Message);
            }
        }

        private static void RemoveUninstallEntry()
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Sukun", false);
            }
            catch
            {
            }
        }

        private static void WriteUninstallScript(string directory)
        {
            var content = string.Format(CultureInfo.InvariantCulture,
@"param([switch]$RemoveData)
$ErrorActionPreference = 'SilentlyContinue'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
Get-Process Sukun | Stop-Process -Force
Start-Sleep -Milliseconds 300
Remove-Item (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Sukun.lnk') -Force
Remove-Item (Join-Path ([Environment]::GetFolderPath('Desktop')) 'Sukun.lnk') -Force
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Sukun' -Recurse -Force
Set-Location $env:TEMP
Remove-Item $dir -Recurse -Force
if ($RemoveData) {{ Remove-Item (Join-Path $env:LOCALAPPDATA 'Sukun') -Recurse -Force }}
");
            try
            {
                File.WriteAllText(Path.Combine(directory, "uninstall.ps1"), content, new UTF8Encoding(true));
            }
            catch (Exception ex)
            {
                Program.Log("uninstall script failed: " + ex.GetBaseException().Message);
            }
        }

        private static void StopSukun()
        {
            try
            {
                foreach (var process in Process.GetProcessesByName("Sukun"))
                {
                    try
                    {
                        process.Kill();
                        process.WaitForExit(3000);
                    }
                    catch
                    {
                    }
                    finally
                    {
                        process.Dispose();
                    }
                }
            }
            catch
            {
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }
    }

    internal static class NativeMethods
    {
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }

    internal static class ThemeResourcesExtensions
    {
        public static bool IsDarkForWindow()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    return key != null && Convert.ToInt32(key.GetValue("AppsUseLightTheme", 1)) == 0;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
