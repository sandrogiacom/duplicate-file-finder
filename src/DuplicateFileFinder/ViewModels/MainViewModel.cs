using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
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
    private readonly FileRemovalService _removalService = new();
    private readonly IDialogService _dialogs;
    private readonly Dictionary<ScanMode, ModeSessionViewModel> _sessions = new();
    private AppPage _page = AppPage.Home;
    private AppSettings _settings;
    private string _toastMessage = string.Empty;
    private bool _toastVisible;
    private DateTime _statusTime;

    public MainViewModel(IDialogService dialogs)
    {
        _dialogs = dialogs;
        _settingsService = new SettingsService();
        _settings = _settingsService.Load();

        NavItems =
        [
            new NavItem(AppPage.Home, "Home", "IcoHouseDoorFill"),
            new NavItem(AppPage.Duplicates, "Duplicate Files", "IcoFiles"),
            new NavItem(AppPage.Photos, "Similar Photos", "IcoImages"),
            new NavItem(AppPage.Videos, "Similar Videos", "IcoFilm"),
            new NavItem(AppPage.Settings, "Settings", "IcoGearFill"),
            new NavItem(AppPage.Help, "Help", "IcoQuestionCircleFill")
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

    public ObservableCollection<ThemeOption> ThemeOptions { get; } =
    [
        new(AppTheme.Light, "Light"),
        new(AppTheme.Dark, "Dark"),
        new(AppTheme.System, "System")
    ];

    public ObservableCollection<OptionItem> OverwritePassOptions { get; } =
    [
        new("1 pass — fast (zeros only)", 1),
        new("2 passes — zeros + random data", 2),
        new("3 passes — zeros + 2× random data", 3)
    ];

    public string VersionText
    {
        get
        {
            Version? v = Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? "1.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public string SettingsPath => _settingsService.SettingsPath;

    public string FfmpegStatusText
    {
        get
        {
            FfmpegPaths? paths = FfmpegLocator.Locate(_settings.FfmpegFolder);
            return paths is null
                ? "FFmpeg was not found. Similar Videos needs ffmpeg.exe. Install it with \"winget install Gyan.FFmpeg\" or point to the folder below."
                : $"FFmpeg ready: {paths.Ffmpeg}";
        }
    }

    public bool IsFfmpegMissing => FfmpegLocator.Locate(_settings.FfmpegFolder) is null;

    public string ThemeDescription => _settings.Theme switch
    {
        AppTheme.Light => "Light appearance",
        AppTheme.Dark => "Dark appearance",
        _ => ThemeManager.IsDarkActive ? "Following Windows (currently dark)" : "Following Windows (currently light)"
    };

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        ApplySettings();
        _settingsService.Save(_settings);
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
    public string ToastMessage
    {
        get => _toastMessage;
        private set => SetProperty(ref _toastMessage, value);
    }

    public bool ToastVisible
    {
        get => _toastVisible;
        private set => SetProperty(ref _toastVisible, value);
    }

    public void ShowToast(string message)
    {
        ToastMessage = message;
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
        var session = new ModeSessionViewModel(mode, _settings, _duplicateService, _photoService, _videoService, _removalService, _dialogs);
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
            "Reset all settings?",
            "Theme, scanning, similarity and cleaning options will be restored to their default values.",
            string.Empty,
            "Reset", "Cancel", danger: false);
        if (!confirmed) return;

        _settings.ResetToDefaults();
        ApplySettings();
        _settingsService.Save(_settings);
        ShowToast("Settings were reset to their defaults");
    }
}

public sealed class ThemeOption
{
    public ThemeOption(AppTheme mode, string label)
    {
        Mode = mode;
        Label = label;
    }

    public AppTheme Mode { get; }
    public string Label { get; }
}
