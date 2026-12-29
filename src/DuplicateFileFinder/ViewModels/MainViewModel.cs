using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using DuplicateFileFinder.Controls;
using DuplicateFileFinder.Models;
using DuplicateFileFinder.Services;

namespace DuplicateFileFinder.ViewModels;

/// <summary>Root view model: navigation, settings, shared services and the three scan sessions.</summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly SettingsService _settingsService;
    private readonly DuplicateScanService _duplicateService = new();
    private readonly PhotoScanService _photoService = new();
    private readonly VideoScanService _videoService = new();
    private readonly FileRemovalService _removalService;
    private readonly IDialogService _dialogs;
    private readonly LocalizationService _localization;
    private readonly Dictionary<ScanMode, ModeSessionViewModel> _sessions = new();
    private AppPage _page = AppPage.Home;
    private AppSettings _settings;
    private string _toastMessage = string.Empty;
    private string? _toastResourceKey;
    private object?[] _toastArguments = [];
    private bool _toastVisible;
    private DateTime _statusTime;

    public MainViewModel(IDialogService dialogs)
    {
        _dialogs = dialogs;
        _settingsService = new SettingsService();
        _settings = _settingsService.Load();
        _localization = App.Localization;
        _localization.SetLanguage(LocalizationService.ResolveLanguage(_settings.UiLanguage, CultureInfo.CurrentUICulture.Name));
        _removalService = new FileRemovalService(_localization);
        _localization.PropertyChanged += OnLocalizationChanged;

        ThemeOptions =
        [
            new(AppTheme.Light, _localization["ThemeLight"]),
            new(AppTheme.Dark, _localization["ThemeDark"]),
            new(AppTheme.System, _localization["ThemeSystem"])
        ];
        OverwritePassOptions =
        [
            new(_localization["OverwriteOnePass"], 1),
            new(_localization["OverwriteTwoPasses"], 2),
            new(_localization["OverwriteThreePasses"], 3)
        ];
        UiLanguageOptions =
        [
            new(_localization["LanguagePortugueseBrazil"], "pt-BR"),
            new(_localization["LanguageEnglishUnitedStates"], "en-US")
        ];

        NavItems =
        [
            new NavItem(AppPage.Home, _localization["NavHome"], "IcoHouseDoorFill"),
            new NavItem(AppPage.Duplicates, _localization["NavDuplicateFiles"], "IcoFiles"),
            new NavItem(AppPage.Photos, _localization["NavSimilarPhotos"], "IcoImages"),
            new NavItem(AppPage.Videos, _localization["NavSimilarVideos"], "IcoFilm"),
            new NavItem(AppPage.Settings, _localization["NavSettings"], "IcoGearFill"),
            new NavItem(AppPage.Help, _localization["NavHelp"], "IcoQuestionCircleFill")
        ];

        DuplicateSession = CreateSession(ScanMode.DuplicateFiles);
        PhotoSession = CreateSession(ScanMode.SimilarPhotos);
        VideoSession = CreateSession(ScanMode.SimilarVideos);

        NavigateCommand = new RelayCommand(p =>
        {
            if (p is AppPage page) Page = page;
            else if (p is NavItem item) Page = item.Page;
        });
        OpenFolderCommand = new RelayCommand(p => { if (p is string path) ShellService.OpenFolder(path); });
        OpenUrlCommand = new RelayCommand(p => { if (p is string url) ShellService.OpenUrl(url); });
        OpenSettingsCommand = new RelayCommand(() => Page = AppPage.Settings);
        SetThemeCommand = new RelayCommand(p =>
        {
            if (p is string text && Enum.TryParse<AppTheme>(text, ignoreCase: true, out AppTheme mode)) _settings.Theme = mode;
            else if (p is AppTheme mode2) _settings.Theme = mode2;
        });
        ResetSettingsCommand = new RelayCommand(ResetSettings);
        OpenSettingsFolderCommand = new RelayCommand(() => ShellService.OpenFolder(Path.GetDirectoryName(_settingsService.SettingsPath) ?? string.Empty));
        SetPhotoLevelCommand = new RelayCommand(p =>
        {
            if (ComparisonPresets.TryParseLevel(p, out ComparisonLevel level)) _settings.PhotoMatchLevel = level;
        });
        SetVideoLevelCommand = new RelayCommand(p =>
        {
            if (ComparisonPresets.TryParseLevel(p, out ComparisonLevel level)) _settings.VideoMatchLevel = level;
        });
        SetDuplicateMatchModeCommand = new RelayCommand(p =>
        {
            if (ComparisonPresets.TryParseDuplicateMatchMode(p, out DuplicateMatchMode matchMode)) _settings.DuplicateMatchMode = matchMode;
        });

        _settings.PropertyChanged += OnSettingsChanged;
        ApplySettings();
        NavItems[0].IsSelected = true;
    }

    // ------------------------------------------------------------------ navigation
    public IReadOnlyList<NavItem> NavItems { get; }

    public AppPage Page
    {
        get => _page;
        set
        {
            if (!SetProperty(ref _page, value)) return;
            foreach (NavItem item in NavItems) item.IsSelected = item.Page == value;
            OnPropertyChanged(nameof(IsHomeVisible));
            OnPropertyChanged(nameof(IsDuplicateVisible));
            OnPropertyChanged(nameof(IsPhotosVisible));
            OnPropertyChanged(nameof(IsVideosVisible));
            OnPropertyChanged(nameof(IsSettingsVisible));
            OnPropertyChanged(nameof(IsHelpVisible));
            OnPropertyChanged(nameof(PageIcon));
        }
    }

    public bool IsHomeVisible => _page == AppPage.Home;
    public bool IsDuplicateVisible => _page == AppPage.Duplicates;
    public bool IsPhotosVisible => _page == AppPage.Photos;
    public bool IsVideosVisible => _page == AppPage.Videos;
    public bool IsSettingsVisible => _page == AppPage.Settings;
    public bool IsHelpVisible => _page == AppPage.Help;

    public Geometry? PageIcon => _page switch
    {
        AppPage.Home => IconResources.Get("IcoHouseDoorFill"),
        AppPage.Duplicates => IconResources.Get("IcoFiles"),
        AppPage.Photos => IconResources.Get("IcoImages"),
        AppPage.Videos => IconResources.Get("IcoFilm"),
        AppPage.Settings => IconResources.Get("IcoGearFill"),
        AppPage.Help => IconResources.Get("IcoQuestionCircleFill"),
        _ => null
    };

    public ModeSessionViewModel DuplicateSession { get; }
    public ModeSessionViewModel PhotoSession { get; }
    public ModeSessionViewModel VideoSession { get; }

    // ------------------------------------------------------------------ settings
    public AppSettings Settings => _settings;
    public string EffectiveUiLanguage => _localization.LanguageCode;
    public XmlLanguage EffectiveLanguage => XmlLanguage.GetLanguage(_localization.Culture.IetfLanguageTag);
    public string DuplicateComparisonSummary => ComparisonPresets.DescribeDuplicate(_settings.DuplicateMatchMode, _localization);
    public string PhotoComparisonSummary => ComparisonPresets.DescribePhoto(_settings.PhotoMatchLevel, _settings.PhotoThreshold, _settings.PhotoColorTolerance, _localization);
    public string VideoComparisonSummary => ComparisonPresets.DescribeVideo(_settings.VideoMatchLevel, _settings.VideoThreshold, _settings.VideoDurationToleranceSeconds, _settings.VideoColorTolerance, _localization);

    public ObservableCollection<ThemeOption> ThemeOptions { get; }
    public ObservableCollection<OptionItem> OverwritePassOptions { get; }
    public ObservableCollection<OptionItem> UiLanguageOptions { get; }

    public void SetUiLanguage(string languageCode)
    {
        if (languageCode is "pt-BR" or "en-US") _settings.UiLanguage = languageCode;
    }

    public string VersionText
    {
        get
        {
            Version? v = Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? "1.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public string VersionLabel => $"{_localization["Version"]} {VersionText}";

    public string SettingsPath => _settingsService.SettingsPath;

    public string FfmpegStatusText
    {
        get
        {
            FfmpegPaths? paths = FfmpegLocator.Locate(_settings.FfmpegFolder);
            return paths is null
                ? _localization["FfmpegNotFoundStatus"]
                : _localization.Format("FfmpegReadyStatus", paths.Ffmpeg);
        }
    }

    public bool IsFfmpegMissing => FfmpegLocator.Locate(_settings.FfmpegFolder) is null;

    public string ThemeDescription => _settings.Theme switch
    {
        AppTheme.Light => _localization["ThemeLightDescription"],
        AppTheme.Dark => _localization["ThemeDarkDescription"],
        _ => _localization[ThemeManager.IsDarkActive ? "ThemeFollowingWindowsDark" : "ThemeFollowingWindowsLight"]
    };

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.UiLanguage))
        {
            _localization.SetLanguage(LocalizationService.ResolveLanguage(_settings.UiLanguage, CultureInfo.CurrentUICulture.Name));
            OnPropertyChanged(nameof(EffectiveUiLanguage));
        }
        ApplySettings();
        OnPropertyChanged(nameof(DuplicateComparisonSummary));
        OnPropertyChanged(nameof(PhotoComparisonSummary));
        OnPropertyChanged(nameof(VideoComparisonSummary));
        _settingsService.Save(_settings);
    }

    private void OnLocalizationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != "Item[]") return;

        string[] navKeys = ["NavHome", "NavDuplicateFiles", "NavSimilarPhotos", "NavSimilarVideos", "NavSettings", "NavHelp"];
        for (int i = 0; i < NavItems.Count; i++) NavItems[i].SetLabel(_localization[navKeys[i]]);

        ThemeOptions[0].SetLabel(_localization["ThemeLight"]);
        ThemeOptions[1].SetLabel(_localization["ThemeDark"]);
        ThemeOptions[2].SetLabel(_localization["ThemeSystem"]);
        OverwritePassOptions[0].SetLabel(_localization["OverwriteOnePass"]);
        OverwritePassOptions[1].SetLabel(_localization["OverwriteTwoPasses"]);
        OverwritePassOptions[2].SetLabel(_localization["OverwriteThreePasses"]);
        UiLanguageOptions[0].SetLabel(_localization["LanguagePortugueseBrazil"]);
        UiLanguageOptions[1].SetLabel(_localization["LanguageEnglishUnitedStates"]);
        OnPropertyChanged(nameof(VersionLabel));
        OnPropertyChanged(nameof(EffectiveLanguage));
        OnPropertyChanged(nameof(FfmpegStatusText));
        OnPropertyChanged(nameof(ThemeDescription));
        OnPropertyChanged(nameof(ToastMessage));
        OnPropertyChanged(nameof(DuplicateComparisonSummary));
        OnPropertyChanged(nameof(PhotoComparisonSummary));
        OnPropertyChanged(nameof(VideoComparisonSummary));
    }

    private void ApplySettings()
    {
        ThemeManager.Apply(_settings.Theme);
        ThumbnailService.FfmpegFolder = _settings.FfmpegFolder ?? string.Empty;
        OnPropertyChanged(nameof(FfmpegStatusText));
        OnPropertyChanged(nameof(IsFfmpegMissing));
        OnPropertyChanged(nameof(ThemeDescription));
    }

    /// <summary>Persists settings immediately (called by the view when controls lose focus).</summary>
    public void SaveSettings() => _settingsService.Save(_settings);

    // ------------------------------------------------------------------ toast
    public string ToastMessage => _toastResourceKey is null ? _toastMessage : _localization.Format(_toastResourceKey, _toastArguments);

    public bool ToastVisible
    {
        get => _toastVisible;
        private set => SetProperty(ref _toastVisible, value);
    }

    public void ShowToast(string message)
    {
        _toastResourceKey = null;
        _toastArguments = [];
        _toastMessage = message;
        OnPropertyChanged(nameof(ToastMessage));
        ToastVisible = true;
        _statusTime = DateTime.UtcNow;
    }

    public void ShowToast(LocalizedMessage message)
    {
        _toastResourceKey = message.Key;
        _toastArguments = message.Arguments;
        OnPropertyChanged(nameof(ToastMessage));
        ToastVisible = true;
        _statusTime = DateTime.UtcNow;
    }

    /// <summary>Called periodically by the window to auto-dismiss the toast.</summary>
    public void TickToast()
    {
        if (ToastVisible && (DateTime.UtcNow - _statusTime).TotalSeconds >= 3.6) ToastVisible = false;
    }

    // ------------------------------------------------------------------ session factory
    private ModeSessionViewModel CreateSession(ScanMode mode)
    {
        var session = new ModeSessionViewModel(mode, _settings, _duplicateService, _photoService, _videoService, _removalService, _dialogs, _localization);
        session.ToastRequested += ShowToast;
        _sessions[mode] = session;
        return session;
    }

    public RelayCommand NavigateCommand { get; }
    public RelayCommand OpenFolderCommand { get; }
    public RelayCommand OpenUrlCommand { get; }
    public RelayCommand OpenSettingsCommand { get; }
    public RelayCommand SetThemeCommand { get; }
    public RelayCommand ResetSettingsCommand { get; }
    public RelayCommand OpenSettingsFolderCommand { get; }
    public RelayCommand SetPhotoLevelCommand { get; }
    public RelayCommand SetVideoLevelCommand { get; }
    public RelayCommand SetDuplicateMatchModeCommand { get; }

    private void ResetSettings()
    {
        bool confirmed = _dialogs.Confirm(
            _localization["ResetSettingsTitle"],
            _localization["ResetSettingsMessage"],
            string.Empty,
            _localization["ResetSettingsButton"], _localization["DialogCancelButton"], danger: false);
        if (!confirmed) return;

        _settings.ResetToDefaults();
        ApplySettings();
        _settingsService.Save(_settings);
        ShowToast(new LocalizedMessage("ResetSettingsToast", []));
    }
}

public sealed class ThemeOption : ObservableObject
{
    private string _label;

    public ThemeOption(AppTheme mode, string label)
    {
        Mode = mode;
        _label = label;
    }

    public AppTheme Mode { get; }
    public string Label => _label;
    public void SetLabel(string label) => SetProperty(ref _label, label, nameof(Label));
}
