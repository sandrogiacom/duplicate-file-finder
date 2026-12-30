using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using DuplicateFileFinder.Controls;
using DuplicateFileFinder.Models;
using DuplicateFileFinder.Services;

namespace DuplicateFileFinder.ViewModels;

/// <summary>
/// One scan mode (Duplicate Files, Similar Photos or Similar Videos): folder selection, scanning
/// progress, results, sorting/filtering, selection helpers and the clean/delete workflow.
/// </summary>
public sealed class ModeSessionViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly DuplicateScanService _duplicateService;
    private readonly PhotoScanService _photoService;
    private readonly VideoScanService _videoService;
    private readonly FileRemovalService _removalService;
    private readonly IDialogService _dialogs;
    private readonly LocalizationService _localization;
    private readonly IAppLog _appLog;
    private readonly List<GroupViewModel> _allGroups = new();
    private readonly Progress<ScanProgress> _progress;

    private CancellationTokenSource? _cts;
    private ScanPhase _phase = ScanPhase.SelectFolders;
    private string _progressStage = string.Empty;
    private string _progressDetail = string.Empty;
    private ScanProgress? _lastProgress;
    private double _progressPercent;
    private bool _progressIndeterminate = true;
    private int _foundCount;
    private long _totalSize;
    private int _selectedCount;
    private long _selectedSize;
    private OptionItem _selectedSort;
    private bool _sortDescending = true;
    private FileCategory _filter = FileCategory.All;
    private GroupViewModel? _selectedGroup;
    private FileItem? _selectedFile;
    private bool _isRemoving;
    private string _busyText = string.Empty;
    private string? _busyResourceKey;
    private object?[] _busyArguments = [];
    private string _emptyTitle = string.Empty;
    private string _emptyMessage = string.Empty;

    public ModeSessionViewModel(
        ScanMode mode,
        AppSettings settings,
        DuplicateScanService duplicateService,
        PhotoScanService photoService,
        VideoScanService videoService,
        FileRemovalService removalService,
        IDialogService dialogs,
        IAppLog appLog,
        LocalizationService? localization = null)
    {
        Mode = mode;
        _settings = settings;
        _duplicateService = duplicateService;
        _photoService = photoService;
        _videoService = videoService;
        _removalService = removalService;
        _dialogs = dialogs;
        _appLog = appLog;
        _localization = localization ?? new LocalizationService();
        _progress = new Progress<ScanProgress>(OnProgress);

        (ModeIconKey, TileKey) = mode switch
        {
            ScanMode.DuplicateFiles => ("IcoFiles", "TileBlue"),
            ScanMode.SimilarPhotos => ("IcoImages", "TileGreen"),
            _ => (
                "IcoFilm",
                "TilePurple")
        };

        ModeIcon = IconResources.Get(ModeIconKey);

        SortOptions = BuildSortOptions(mode);
        _selectedSort = SortOptions.FirstOrDefault(o => (SortField)o.Value == SortField.AccessedTime) ?? SortOptions[0];
        FilterOptions =
        [
            new OptionItem(_localization["FilterAllFiles"], FileCategory.All),
            new OptionItem(_localization["FilterDocuments"], FileCategory.Documents),
            new OptionItem(_localization["FilterImages"], FileCategory.Images),
            new OptionItem(_localization["FilterVideos"], FileCategory.Videos),
            new OptionItem(_localization["FilterOthers"], FileCategory.Others)
        ];

        KnownFolders = new ObservableCollection<KnownFolderItem>(
            FolderProvider.GetKnownFolders().Select(d => new KnownFolderItem(d, KnownIconKey(d.Key), _localization)));

        _settings.PropertyChanged += OnSettingsChanged;
        _localization.PropertyChanged += OnLocalizationChanged;

        StartScanCommand = new RelayCommand(() => _ = StartScanAsync(), () => Folders.Count > 0 && Phase != ScanPhase.Scanning);
        CancelScanCommand = new RelayCommand(CancelScan, () => Phase == ScanPhase.Scanning);
        ChangeFoldersCommand = new RelayCommand(ChangeFolders);
        BackToResultsCommand = new RelayCommand(BackToResults, () => _allGroups.Count > 0);
        AddKnownFolderCommand = new RelayCommand(p => { if (p is KnownFolderItem k) AddFolders([k.Path]); });
        RemoveFolderCommand = new RelayCommand(p => { if (p is ScanFolder f) Folders.Remove(f); });
        ToggleGroupCommand = new RelayCommand(p => { if (p is GroupViewModel g) ToggleGroup(g); });
        ToggleAllCommand = new RelayCommand(ToggleAll);
        AutoSelectAllCommand = new RelayCommand(AutoSelectAll);
        UnselectAllCommand = new RelayCommand(UnselectAll);
        ToggleSortDirectionCommand = new RelayCommand(() => SortDescending = !SortDescending);
        ToggleExpandCommand = new RelayCommand(p => { if (p is GroupViewModel g) g.IsExpanded = !g.IsExpanded; });
        RunRemovalCommand = new RelayCommand(() => _ = RunRemovalAsync(_settings.PreferredRemovalMethod), () => _selectedCount > 0 && !IsRemoving);
        UseRecycleBinCommand = new RelayCommand(() => _settings.PreferredRemovalMethod = RemovalMethod.RecycleBin);
        UsePermanentDeleteCommand = new RelayCommand(() => _settings.PreferredRemovalMethod = RemovalMethod.Permanent);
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

        Folders.CollectionChanged += (_, _) =>
        {
            UpdateKnownFolders();
            OnPropertyChanged(nameof(HasFolders));
            OnPropertyChanged(nameof(HasPreviousResults));
            StartScanCommand.RaiseCanExecuteChanged();
        };
    }

    // ------------------------------------------------------------------ identity / text
    public AppSettings Settings => _settings;
    public ScanMode Mode { get; }
    public string Title => _localization[Mode switch
    {
        ScanMode.DuplicateFiles => "ModeDuplicateTitle",
        ScanMode.SimilarPhotos => "ModePhotoTitle",
        _ => "ModeVideoTitle"
    }];
    public string FolderPickerSubtitle => _localization[Mode switch
    {
        ScanMode.DuplicateFiles => "ModeDuplicateFolderSubtitle",
        ScanMode.SimilarPhotos => "ModePhotoFolderSubtitle",
        _ => "ModeVideoFolderSubtitle"
    }];
    public string ResultsSubtitle => _localization[Mode switch
    {
        ScanMode.DuplicateFiles => "ModeDuplicateResultsSubtitle",
        ScanMode.SimilarPhotos => "ModePhotoResultsSubtitle",
        _ => "ModeVideoResultsSubtitle"
    }];
    public string ScanningTitle => _localization[Mode switch
    {
        ScanMode.DuplicateFiles => "ModeScanningDuplicates",
        ScanMode.SimilarPhotos => "ModeScanningPhotos",
        _ => "ModeScanningVideos"
    }];
    public string ScanningHint => Mode switch
    {
        ScanMode.DuplicateFiles => _settings.DuplicateMatchMode switch
        {
            DuplicateMatchMode.SameFileName => _localization["ModeDuplicateByFileNameHint"],
            DuplicateMatchMode.SameBaseName => _localization["ModeDuplicateByBaseNameHint"],
            _ => _localization["ModeDuplicateByContentHint"]
        },
        ScanMode.SimilarPhotos => _settings.PhotoExactOnly
            ? _localization["ModePhotoExactHint"]
            : _localization["ModePhotoVisualHint"],
        _ => _settings.VideoExactOnly
            ? _localization["ModeVideoExactHint"]
            : _localization["ModeVideoVisualHint"]
    };
    public string FoundLabel => _localization[Mode == ScanMode.DuplicateFiles ? "ModeDuplicatesFoundLabel" : "ModeFilesFoundLabel"];
    public string ModeIconKey { get; }
    public string TileKey { get; }
    public Geometry? ModeIcon { get; }
    /// <summary>Resolved lazily so the theme dictionaries are loaded by the time the first view binds to it.</summary>
    public Brush? ModeTileBrush => Application.Current?.TryFindResource(TileKey) as Brush;

    public bool IsDuplicateMode => Mode == ScanMode.DuplicateFiles;
    public bool IsPhotoMode => Mode == ScanMode.SimilarPhotos;
    public bool IsVideoMode => Mode == ScanMode.SimilarVideos;
    public bool IsSimilarMode => Mode != ScanMode.DuplicateFiles;

    // ------------------------------------------------------------------ collections & options
    public ObservableCollection<ScanFolder> Folders { get; } = new();
    public ObservableCollection<KnownFolderItem> KnownFolders { get; }
    public ObservableCollection<GroupViewModel> Groups { get; } = new();
    public IReadOnlyList<OptionItem> SortOptions { get; }
    public IReadOnlyList<OptionItem> FilterOptions { get; }

    public event Action<LocalizedMessage>? ToastRequested;

    // ------------------------------------------------------------------ phase / progress
    public ScanPhase Phase
    {
        get => _phase;
        private set
        {
            if (!SetProperty(ref _phase, value)) return;
            OnPropertyChanged(nameof(IsSelectVisible));
            OnPropertyChanged(nameof(IsScanningVisible));
            OnPropertyChanged(nameof(IsDuplicateResultsVisible));
            OnPropertyChanged(nameof(IsSimilarResultsVisible));
            OnPropertyChanged(nameof(IsResultsVisible));
            OnPropertyChanged(nameof(ActiveSubtitle));
            OnPropertyChanged(nameof(HasPreviousResults));
            StartScanCommand.RaiseCanExecuteChanged();
            CancelScanCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsResultsVisible => Phase == ScanPhase.Results;
    public string ActiveSubtitle => Phase switch
    {
        ScanPhase.Scanning => ScanningTitle,
        ScanPhase.Results => ResultsSubtitle,
        _ => FolderPickerSubtitle
    };

    public bool IsSelectVisible => Phase == ScanPhase.SelectFolders;
    public bool IsScanningVisible => Phase == ScanPhase.Scanning;
    public bool IsDuplicateResultsVisible => Phase == ScanPhase.Results && Mode == ScanMode.DuplicateFiles;
    public bool IsSimilarResultsVisible => Phase == ScanPhase.Results && Mode != ScanMode.DuplicateFiles;
    public bool HasPreviousResults => Phase == ScanPhase.SelectFolders && _allGroups.Count > 0;
    public bool HasFolders => Folders.Count > 0;

    public string ProgressStage { get => _progressStage; private set => SetProperty(ref _progressStage, value); }
    public string ProgressDetail { get => _progressDetail; private set => SetProperty(ref _progressDetail, value); }
    public double ProgressPercent
    {
        get => _progressPercent;
        private set
        {
            if (SetProperty(ref _progressPercent, value)) OnPropertyChanged(nameof(ProgressPercentText));
        }
    }
    public bool ProgressIndeterminate { get => _progressIndeterminate; private set => SetProperty(ref _progressIndeterminate, value); }
    public string ProgressPercentText => _progressPercent.ToString("0", _localization.Culture) + "%";

    // ------------------------------------------------------------------ statistics
    public int FilesFound => _foundCount;
    public long TotalSize => _totalSize;
    public int SelectedCount => _selectedCount;
    public long SelectedSize => _selectedSize;
    public string FoundText => Format.Count(_foundCount, _localization.Culture);
    public string TotalSizeText => Format.Bytes(_totalSize, _localization.Culture);
    public string SelectedSubText => _localization.Format("SelectedCountLabel", _selectedCount);
    public string SelectedSizeText => _localization.Format("SelectedSizeLabel", Format.Bytes(_selectedSize, _localization.Culture));
    public string SelectionSummary => _selectedCount == 0
        ? _localization["NoFilesSelected"]
        : _localization.Format("SelectedFilesSummary", _selectedCount, Format.Bytes(_selectedSize, _localization.Culture));

    // ------------------------------------------------------------------ sorting / filtering
    public OptionItem SelectedSort
    {
        get => _selectedSort;
        set
        {
            if (value is null || !SetProperty(ref _selectedSort, value)) return;
            RebuildView();
        }
    }

    public bool SortDescending
    {
        get => _sortDescending;
        set
        {
            if (!SetProperty(ref _sortDescending, value)) return;
            OnPropertyChanged(nameof(SortDirectionIcon));
            OnPropertyChanged(nameof(SortDirectionToolTip));
            RebuildView();
        }
    }

    public Geometry? SortDirectionIcon => IconResources.Get(_sortDescending ? "IcoSortDown" : "IcoSortUp");
    public string SortDirectionToolTip => _localization[_sortDescending ? "SortDescendingTooltip" : "SortAscendingTooltip"];

    public FileCategory Filter
    {
        get => _filter;
        set
        {
            if (!SetProperty(ref _filter, value)) return;
            RebuildView();
        }
    }

    // ------------------------------------------------------------------ selection / results
    public bool HasGroups => Groups.Count > 0;
    public bool ShowEmptyState => !HasGroups;
    public string EmptyTitle { get => _emptyTitle; private set => SetProperty(ref _emptyTitle, value); }
    public string EmptyMessage { get => _emptyMessage; private set => SetProperty(ref _emptyMessage, value); }
    public string DuplicateComparisonSummary => ComparisonPresets.DescribeDuplicate(_settings.DuplicateMatchMode, _localization);
    public string PhotoComparisonSummary => ComparisonPresets.DescribePhoto(_settings.PhotoMatchLevel, _settings.PhotoThreshold, _settings.PhotoColorTolerance, _localization);
    public string VideoComparisonSummary => ComparisonPresets.DescribeVideo(_settings.VideoMatchLevel, _settings.VideoThreshold, _settings.VideoDurationToleranceSeconds, _settings.VideoColorTolerance, _localization);

    public GroupViewModel? SelectedGroup
    {
        get => _selectedGroup;
        set
        {
            if (!SetProperty(ref _selectedGroup, value)) return;
            OnPropertyChanged(nameof(HasSelectedGroup));
        }
    }

    public bool HasSelectedGroup => _selectedGroup is not null;

    public FileItem? SelectedFile
    {
        get => _selectedFile;
        private set
        {
            if (!SetProperty(ref _selectedFile, value)) return;
            OnPropertyChanged(nameof(HasSelectedFile));
        }
    }

    public bool HasSelectedFile => _selectedFile is not null;

    public bool? AllGroupsCheckState
    {
        get
        {
            if (Groups.Count == 0) return false;
            bool allAuto = true, allNone = true;
            foreach (GroupViewModel g in Groups)
            {
                if (g.GroupCheckState != true) allAuto = false;
                if (g.GroupCheckState != false) allNone = false;
            }
            return allAuto ? true : allNone ? false : null;
        }
    }

    public bool IsRemoving
    {
        get => _isRemoving;
        private set
        {
            if (SetProperty(ref _isRemoving, value)) RunRemovalCommand.RaiseCanExecuteChanged();
        }
    }

    public string BusyText => _busyResourceKey is null ? _busyText : _localization.Format(_busyResourceKey, _busyArguments);

    public string PrimaryActionText => _localization[_settings.PreferredRemovalMethod == RemovalMethod.Permanent ? "PrimaryActionDeletePermanently" : "PrimaryActionClean"];
    public bool IsPermanentRemoval => _settings.PreferredRemovalMethod == RemovalMethod.Permanent;
    public string PrimaryActionToolTip => IsPermanentRemoval
        ? _localization["PermanentActionTooltip"]
        : _localization["RecycleActionTooltip"];
    public string RemovalHint => IsPermanentRemoval
        ? _localization["PermanentRemovalHint"]
        : _localization["RecycleRemovalHint"];

    private void SetBusyText(string? resourceKey, params object?[] arguments)
    {
        _busyResourceKey = resourceKey;
        _busyArguments = arguments;
        _busyText = string.Empty;
        OnPropertyChanged(nameof(BusyText));
    }

    // ------------------------------------------------------------------ commands
    public RelayCommand StartScanCommand { get; }
    public RelayCommand CancelScanCommand { get; }
    public RelayCommand ChangeFoldersCommand { get; }
    public RelayCommand BackToResultsCommand { get; }
    public RelayCommand AddKnownFolderCommand { get; }
    public RelayCommand RemoveFolderCommand { get; }
    public RelayCommand ToggleGroupCommand { get; }
    public RelayCommand ToggleAllCommand { get; }
    public RelayCommand AutoSelectAllCommand { get; }
    public RelayCommand UnselectAllCommand { get; }
    public RelayCommand ToggleSortDirectionCommand { get; }
    public RelayCommand ToggleExpandCommand { get; }
    public RelayCommand RunRemovalCommand { get; }
    public RelayCommand UseRecycleBinCommand { get; }
    public RelayCommand UsePermanentDeleteCommand { get; }
    public RelayCommand SetPhotoLevelCommand { get; }
    public RelayCommand SetVideoLevelCommand { get; }
    public RelayCommand SetDuplicateMatchModeCommand { get; }

    // ------------------------------------------------------------------ folder management
    public void AddFolders(IEnumerable<string> paths)
    {
        foreach (string raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string normalized;
            try
            {
                normalized = Path.GetFullPath(raw.Trim().Trim('"'));
            }
            catch
            {
                continue;
            }

            if (!Directory.Exists(normalized)) continue;
            if (Folders.Any(f => PathEquals(f.Path, normalized))) continue;
            Folders.Add(new ScanFolder(normalized));
        }
    }

    private static bool PathEquals(string a, string b)
    {
        try
        {
            return string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void UpdateKnownFolders()
    {
        foreach (KnownFolderItem known in KnownFolders)
        {
            known.IsAdded = Folders.Any(f => PathEquals(f.Path, known.Path));
        }
    }

    private static string KnownIconKey(string key) => key switch
    {
        FolderProvider.DocumentsKey => "IcoFileEarmarkTextFill",
        FolderProvider.DownloadsKey => "IcoDownload",
        FolderProvider.MusicKey => "IcoMusicNoteBeamed",
        FolderProvider.PicturesKey => "IcoImage",
        FolderProvider.VideosKey => "IcoCameraVideoFill",
        _ => "IcoPersonFill"
    };

    private void ChangeFolders()
    {
        if (Phase == ScanPhase.Scanning)
        {
            _cts?.Cancel();
            return;
        }
        Phase = ScanPhase.SelectFolders;
    }

    private void BackToResults()
    {
        if (_allGroups.Count == 0) return;
        Phase = ScanPhase.Results;
    }

    // ------------------------------------------------------------------ scanning
    private void OnProgress(ScanProgress progress)
    {
        _lastProgress = progress;
        RefreshProgressText();
        ProgressIndeterminate = progress.IsIndeterminate;
        ProgressPercent = progress.IsIndeterminate ? 0 : progress.Percent;
    }

    private void RefreshProgressText()
    {
        if (_lastProgress is null) return;
        ProgressStage = _localization[_lastProgress.StageKey];
        ProgressDetail = _localization.Format(_lastProgress.DetailKey, _lastProgress.Arguments);
    }

    private void CancelScan() => _cts?.Cancel();

    private async Task StartScanAsync()
    {
        if (Phase == ScanPhase.Scanning) return;

        var specs = Folders
            .Where(f => Directory.Exists(f.Path))
            .Select(f => new FolderSpec(f.Path, f.IncludeSubfolders))
            .ToList();
        if (specs.Count == 0)
        {
            _dialogs.ShowMessage(_localization["DialogNoFoldersTitle"], _localization["DialogNoFoldersMessage"]);
            return;
        }

        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        CancellationToken token = _cts.Token;

        _lastProgress = new ScanProgress("ProgressStagePreparingScan", 0, "ProgressScanningSelectedFolders", [], IsIndeterminate: true);
        RefreshProgressText();
        ProgressDetail = string.Empty;
        ProgressIndeterminate = true;
        ProgressPercent = 0;
        Phase = ScanPhase.Scanning;
        _appLog.Info("scan.started", "scan", FormattableString.Invariant($"mode={Mode}; folders={specs.Count}"));

        try
        {
            ScanOptions options = _settings.ToScanOptions();
            List<GroupData> data = Mode switch
            {
                ScanMode.DuplicateFiles => await _duplicateService.ScanAsync(specs, options, _progress, token),
                ScanMode.SimilarPhotos => await _photoService.ScanAsync(specs, options, _progress, token),
                _ => await _videoService.ScanAsync(specs, options, _progress, token)
            };

            token.ThrowIfCancellationRequested();
            LoadResults(data);
            long fileCount = data.Sum(group => (long)group.Files.Count);
            _appLog.Info("scan.completed", "scan", FormattableString.Invariant($"mode={Mode}; groups={data.Count}; files={fileCount}"));
            Phase = ScanPhase.Results;
        }
        catch (OperationCanceledException)
        {
            // Return to wherever the user came from; keep previous results if there are any.
            _appLog.Info("scan.cancelled", "scan", FormattableString.Invariant($"mode={Mode}"));
            Phase = _allGroups.Count > 0 ? ScanPhase.Results : ScanPhase.SelectFolders;
        }
        catch (VideoToolsMissingException ex)
        {
            _appLog.Error("scan.failed", "scan", ex, FormattableString.Invariant($"mode={Mode}; reason=video_tools_missing"));
            Phase = _allGroups.Count > 0 ? ScanPhase.Results : ScanPhase.SelectFolders;
            _dialogs.ShowMessage(_localization["DialogFfmpegRequiredTitle"], ex.Message,
                _localization["DialogFfmpegRequiredMessage"], danger: false);
        }
        catch (Exception ex)
        {
            _appLog.Error("scan.failed", "scan", ex, FormattableString.Invariant($"mode={Mode}"));
            Phase = _allGroups.Count > 0 ? ScanPhase.Results : ScanPhase.SelectFolders;
            _dialogs.ShowMessage(_localization.Format("DialogScanFailedTitle", Title), _localization["DialogUnexpectedScanError"], ex.Message, danger: true);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void LoadResults(List<GroupData> data)
    {
        DisposeGroups();
        _allGroups.Clear();
        bool expanded = Mode != ScanMode.DuplicateFiles;
        foreach (GroupData groupData in data)
        {
            var group = new GroupViewModel(groupData.Files, groupData.Best, Mode, expanded, _localization);
            group.SelectionChanged += OnGroupSelectionChanged;
            _allGroups.Add(group);
        }

        SelectedGroup = null;
        SelectFile(null);
        OnPropertyChanged(nameof(HasPreviousResults));
        BackToResultsCommand.RaiseCanExecuteChanged();
        RebuildView();
        UpdateStats();
    }

    private void DisposeGroups()
    {
        foreach (GroupViewModel group in _allGroups)
        {
            group.SelectionChanged -= OnGroupSelectionChanged;
            group.Dispose();
        }
    }

    // ------------------------------------------------------------------ view building / sorting
    private void RebuildView()
    {
        GroupViewModel? previousGroup = _selectedGroup;
        FileItem? previousFile = _selectedFile;

        List<GroupViewModel> view = BuildView();
        Groups.Clear();
        foreach (GroupViewModel group in view) Groups.Add(group);

        OnPropertyChanged(nameof(HasGroups));
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(AllGroupsCheckState));
        UpdateEmptyState();

        if (Mode == ScanMode.DuplicateFiles)
        {
            if (previousGroup is not null && view.Contains(previousGroup)) SelectedGroup = previousGroup;
            else SelectedGroup = view.Count > 0 ? view[0] : null;
        }
        else
        {
            if (previousFile is not null && view.Any(g => g.Files.Contains(previousFile)))
            {
                SelectFile(previousFile, forceNotify: true);
            }
            else
            {
                SelectFile(view.Count > 0 ? view[0].BestFile : null);
            }
        }
    }

    private List<GroupViewModel> BuildView()
    {
        IEnumerable<GroupViewModel> query = _allGroups;
        if (Mode == ScanMode.DuplicateFiles && _filter != FileCategory.All)
        {
            FileCategory category = _filter;
            query = query.Where(g => g.Files.Any(f => f.Category == category));
        }
        return ApplySort(query, (SortField)_selectedSort.Value, _sortDescending).ToList();
    }

    private static IEnumerable<GroupViewModel> ApplySort(IEnumerable<GroupViewModel> source, SortField field, bool descending)
    {
        StringComparer names = StringComparer.CurrentCultureIgnoreCase;
        return field switch
        {
            SortField.FileName => (descending ? source.OrderByDescending(g => g.Name, names) : source.OrderBy(g => g.Name, names))
                .ThenBy(g => g.TotalSize),
            SortField.FileSize => (descending ? source.OrderByDescending(g => g.TotalSize) : source.OrderBy(g => g.TotalSize))
                .ThenBy(g => g.Name, names),
            SortField.DuplicateCount => (descending ? source.OrderByDescending(g => g.FilesCount) : source.OrderBy(g => g.FilesCount))
                .ThenBy(g => g.Name, names),
            SortField.CreatedTime => (descending ? source.OrderByDescending(g => g.BestFile.Created) : source.OrderBy(g => g.BestFile.Created))
                .ThenBy(g => g.Name, names),
            SortField.ModifiedTime => (descending ? source.OrderByDescending(g => g.BestFile.Modified) : source.OrderBy(g => g.BestFile.Modified))
                .ThenBy(g => g.Name, names),
            SortField.Width => (descending ? source.OrderByDescending(g => g.BestFile.Width) : source.OrderBy(g => g.BestFile.Width))
                .ThenBy(g => g.Name, names),
            SortField.Height => (descending ? source.OrderByDescending(g => g.BestFile.Height) : source.OrderBy(g => g.BestFile.Height))
                .ThenBy(g => g.Name, names),
            _ => (descending ? source.OrderByDescending(g => g.BestFile.Accessed) : source.OrderBy(g => g.BestFile.Accessed))
                .ThenBy(g => g.Name, names)
        };
    }

    private IReadOnlyList<OptionItem> BuildSortOptions(ScanMode mode)
    {
        var options = new List<OptionItem>
        {
            new(_localization["SortAccessedTime"], SortField.AccessedTime),
            new(_localization["SortFileName"], SortField.FileName),
            new(_localization["SortFileSize"], SortField.FileSize)
        };
        if (mode == ScanMode.DuplicateFiles)
        {
            options.Add(new OptionItem(_localization["SortNumberOfDuplicates"], SortField.DuplicateCount));
        }
        options.Add(new OptionItem(_localization["SortCreatedTime"], SortField.CreatedTime));
        options.Add(new OptionItem(_localization["SortModifiedTime"], SortField.ModifiedTime));
        if (mode != ScanMode.DuplicateFiles)
        {
            options.Add(new OptionItem(_localization["SortWidth"], SortField.Width));
            options.Add(new OptionItem(_localization["SortHeight"], SortField.Height));
        }
        return options;
    }

    private void UpdateEmptyState()
    {
        if (_allGroups.Count == 0)
        {
            (EmptyTitle, EmptyMessage) = Mode switch
            {
                ScanMode.DuplicateFiles => _settings.DuplicateMatchMode switch
                {
                    DuplicateMatchMode.SameFileName => (_localization["EmptyDuplicateFileNameTitle"], _localization["EmptyDuplicateFileNameMessage"]),
                    DuplicateMatchMode.SameBaseName => (_localization["EmptyDuplicateBaseNameTitle"], _localization["EmptyDuplicateBaseNameMessage"]),
                    _ => (_localization["EmptyDuplicateContentTitle"], _localization["EmptyDuplicateContentMessage"])
                },
                ScanMode.SimilarPhotos => _settings.PhotoExactOnly
                    ? (_localization["EmptyIdenticalPhotosTitle"], _localization["EmptyIdenticalPhotosMessage"])
                    : (_localization["EmptySimilarPhotosTitle"], _localization["EmptySimilarPhotosMessage"]),
                _ => _settings.VideoExactOnly
                    ? (_localization["EmptyIdenticalVideosTitle"], _localization["EmptyIdenticalVideosMessage"])
                    : (_localization["EmptySimilarVideosTitle"], _localization["EmptySimilarVideosMessage"])
            };
        }
        else if (Groups.Count == 0)
        {
            (EmptyTitle, EmptyMessage) = (_localization["EmptyFilteredDuplicatesTitle"], _localization["EmptyFilteredDuplicatesMessage"]);
        }
    }

    // ------------------------------------------------------------------ selection helpers
    public void ToggleGroup(GroupViewModel group) => group.ToggleAutoSelection();

    private void ToggleAll()
    {
        if (AllGroupsCheckState == true)
        {
            foreach (GroupViewModel group in Groups.ToList()) group.ClearSelection();
        }
        else
        {
            foreach (GroupViewModel group in Groups.ToList()) group.ApplyAutoSelection();
        }
        OnPropertyChanged(nameof(AllGroupsCheckState));
    }

    private void AutoSelectAll()
    {
        foreach (GroupViewModel group in Groups.ToList()) group.ApplyAutoSelection();
        OnPropertyChanged(nameof(AllGroupsCheckState));
    }

    private void UnselectAll()
    {
        foreach (GroupViewModel group in Groups.ToList()) group.ClearSelection();
        OnPropertyChanged(nameof(AllGroupsCheckState));
    }

    private void OnGroupSelectionChanged(object? sender, EventArgs e)
    {
        UpdateStats();
    }

    private void UpdateStats()
    {
        int found = 0;
        long total = 0;
        int selected = 0;
        long selectedSize = 0;
        foreach (GroupViewModel group in _allGroups)
        {
            found += Mode == ScanMode.DuplicateFiles ? group.FilesCount - 1 : group.FilesCount;
            total += group.TotalSize;
            foreach (FileItem file in group.Files)
            {
                if (!file.IsSelected) continue;
                selected++;
                selectedSize += file.Size;
            }
        }

        _foundCount = found;
        _totalSize = total;
        _selectedCount = selected;
        _selectedSize = selectedSize;
        OnPropertyChanged(nameof(FilesFound));
        OnPropertyChanged(nameof(TotalSize));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectedSize));
        OnPropertyChanged(nameof(FoundText));
        OnPropertyChanged(nameof(TotalSizeText));
        OnPropertyChanged(nameof(SelectedSubText));
        OnPropertyChanged(nameof(SelectedSizeText));
        OnPropertyChanged(nameof(SelectionSummary));
        OnPropertyChanged(nameof(AllGroupsCheckState));
        RunRemovalCommand.RaiseCanExecuteChanged();
    }

    /// <summary>Shows the given file in the details pane (similar photos/videos).</summary>
    public void SelectFile(FileItem? file, bool forceNotify = false)
    {
        if (ReferenceEquals(_selectedFile, file) && !forceNotify) return;
        if (_selectedFile is not null && !ReferenceEquals(_selectedFile, file)) _selectedFile.IsActive = false;
        _selectedFile = file;
        if (file is not null) file.IsActive = true;
        OnPropertyChanged(nameof(SelectedFile));
        OnPropertyChanged(nameof(HasSelectedFile));
    }

    public void OpenFileLocation(FileItem file) => ShellService.OpenFileLocation(file.Path);
    public void OpenFile(FileItem file) => ShellService.OpenFile(file.Path);

    // ------------------------------------------------------------------ removal
    private async Task RunRemovalAsync(RemovalMethod method)
    {
        List<FileItem> selected = _allGroups.SelectMany(g => g.Files).Where(f => f.IsSelected).ToList();
        if (selected.Count == 0 || IsRemoving) return;

        long size = selected.Sum(f => f.Size);
        bool permanent = method == RemovalMethod.Permanent;
        IsRemoving = true;
        SetBusyText("BusyConfirmingRemoval");
        try
        {
            bool confirmed = permanent
                ? _dialogs.Confirm(
                    _localization["DialogDeleteSelectedTitle"],
                    _localization["DialogDeleteSelectedMessage"],
                    $"{_localization.Format("DialogFilesCount", selected.Count)}\n{_localization.Format("DialogSpaceToBeFreed", Format.Bytes(size, _localization.Culture))}",
                    _localization["DialogDeleteSelectedButton"], _localization["DialogCancelButton"], danger: true)
                : _dialogs.Confirm(
                    _localization["DialogCleanSelectedTitle"],
                    _localization["DialogCleanSelectedMessage"],
                    $"{_localization.Format("DialogFilesCount", selected.Count)}\n{_localization.Format("DialogSpaceToBeReclaimed", Format.Bytes(size, _localization.Culture))}",
                    _localization["DialogCleanButton"], _localization["DialogCancelButton"], danger: false);
            if (!confirmed) return;

            SetBusyText(permanent ? "BusyDeletingSelectedFiles" : "BusyMovingFilesToRecycleBin");
            await ExecuteRemovalCoreAsync(selected, method);
        }
        finally
        {
            IsRemoving = false;
            SetBusyText(null);
        }
    }

    private async Task ExecuteRemovalCoreAsync(List<FileItem> files, RemovalMethod method)
    {
        RemovalOutcome outcome = await _removalService.RemoveAsync(
            files,
            method,
            (index, total, _) =>
            {
                SetBusyText(method == RemovalMethod.Permanent ? "BusyDeletingFileProgress" : "BusyMovingFileProgress", index, total);
            });

        ApplyRemovalOutcome(outcome, method, files.Count);

        if (outcome.RemovedPaths.Count > 0)
        {
            string action = _localization[method == RemovalMethod.Permanent ? "ToastDeleteAction" : "ToastRecycleAction"];
            ToastRequested?.Invoke(new LocalizedMessage("ToastRemovedFiles", [action, outcome.RemovedPaths.Count, Format.Bytes(outcome.FreedBytes, _localization.Culture)]));
        }

        if (outcome.Errors.Count > 0)
        {
            string details = string.Join("\n", outcome.Errors.Take(6).Select(e => $"{Path.GetFileName(e.Path)}: {e.Message}"));
            if (outcome.Errors.Count > 6) details += $"\n… and {outcome.Errors.Count - 6} more";
            _dialogs.ShowMessage(
                _localization[outcome.RemovedPaths.Count > 0 ? "DialogSomeFilesFailedTitle" : "DialogFilesFailedTitle"],
                _localization.Format("DialogFilesFailedMessage", outcome.Errors.Count),
                details,
                danger: true);
        }
    }

    /// <summary>Context menu action: confirms before moving a single file to the Recycle Bin.</summary>
    public async Task MoveFileToRecycleBinAsync(FileItem file)
    {
        if (IsRemoving) return;
        IsRemoving = true;
        SetBusyText("BusyConfirmingRemoval");
        try
        {
            bool confirmed = _dialogs.Confirm(
                _localization["DialogMoveFileTitle"],
                _localization.Format("DialogMoveFileMessage", file.Name),
                _localization.Format("DialogSize", Format.Bytes(file.Size, _localization.Culture)),
                _localization["MoveToRecycleBin"], _localization["DialogCancelButton"], danger: false);
            if (!confirmed) return;

            SetBusyText("BusyMovingFilesToRecycleBin");
            RemovalOutcome outcome = await _removalService.RemoveAsync([file], RemovalMethod.RecycleBin);
            ApplyRemovalOutcome(outcome, RemovalMethod.RecycleBin, 1);
            if (outcome.RemovedPaths.Count > 0)
                ToastRequested?.Invoke(new LocalizedMessage("ToastMoveFile", [file.Name, Format.Bytes(file.Size, _localization.Culture)]));
            if (outcome.Errors.Count > 0)
                _dialogs.ShowMessage(_localization["DialogMoveFailedTitle"], _localization.Format("DialogMoveFailedMessage", file.Name), outcome.Errors[0].Message, danger: true);
        }
        finally
        {
            IsRemoving = false;
            SetBusyText(null);
        }
    }

    /// <summary>Context menu action: permanently deletes a single file after confirmation.</summary>
    public async Task DeleteFilePermanentlyAsync(FileItem file)
    {
        if (IsRemoving) return;
        IsRemoving = true;
        SetBusyText("BusyConfirmingRemoval");
        try
        {
            bool confirmed = _dialogs.Confirm(
                _localization["DialogDeleteFileTitle"],
                _localization.Format("DialogDeleteFileMessage", file.Name),
                _localization.Format("DialogSize", Format.Bytes(file.Size, _localization.Culture)),
                _localization["DialogDeleteSelectedButton"], _localization["DialogCancelButton"], danger: true);
            if (!confirmed) return;

            SetBusyText("BusyDeletingSelectedFiles");
            await ExecuteRemovalCoreAsync([file], RemovalMethod.Permanent);
        }
        finally
        {
            IsRemoving = false;
            SetBusyText(null);
        }
    }

    private void ApplyRemovalOutcome(RemovalOutcome outcome, RemovalMethod method, int requestedCount)
    {
        string details = FormattableString.Invariant(
            $"mode={Mode}; method={method}; requested={requestedCount}; removed={outcome.RemovedPaths.Count}; failed={outcome.Errors.Count}");
        if (outcome.Errors.Count > 0)
            _appLog.Error("removal.completed_with_errors", "removal", details: details);
        else
            _appLog.Info("removal.completed", "removal", details);

        if (outcome.RemovedPaths.Count == 0) return;
        var removed = new HashSet<string>(outcome.RemovedPaths, StringComparer.OrdinalIgnoreCase);
        bool changed = false;

        for (int i = _allGroups.Count - 1; i >= 0; i--)
        {
            GroupViewModel group = _allGroups[i];
            if (!group.Files.Any(f => removed.Contains(f.Path))) continue;
            changed = true;

            FileItem? previousBest = group.BestFile;
            bool wasExpanded = group.IsExpanded;
            List<FileItem> survivors = group.Files.Where(f => !removed.Contains(f.Path)).ToList();

            group.SelectionChanged -= OnGroupSelectionChanged;
            group.Dispose();
            _allGroups.RemoveAt(i);

            if (survivors.Count < 2) continue;

            FileItem best = survivors.Contains(previousBest) ? previousBest : PickBest(survivors);
            var replacement = new GroupViewModel(survivors, best, Mode, wasExpanded, _localization);
            replacement.SelectionChanged += OnGroupSelectionChanged;
            _allGroups.Insert(i, replacement);
        }

        if (!changed) return;
        OnPropertyChanged(nameof(HasPreviousResults));
        BackToResultsCommand.RaiseCanExecuteChanged();
        RebuildView();
        UpdateStats();
    }

    private FileItem PickBest(List<FileItem> items) => Mode switch
    {
        ScanMode.DuplicateFiles => DuplicateScanService.PickBest(items),
        ScanMode.SimilarPhotos => PhotoScanService.PickBest(items),
        _ => VideoScanService.PickBest(items)
    };

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.PreferredRemovalMethod))
        {
            OnPropertyChanged(nameof(PrimaryActionText));
            OnPropertyChanged(nameof(IsPermanentRemoval));
            OnPropertyChanged(nameof(PrimaryActionToolTip));
            OnPropertyChanged(nameof(RemovalHint));
            return;
        }

        if (e.PropertyName is nameof(AppSettings.PhotoExactOnly) or nameof(AppSettings.VideoExactOnly)
            or nameof(AppSettings.DuplicateMatchMode) or nameof(AppSettings.PhotoThreshold)
            or nameof(AppSettings.PhotoColorTolerance) or nameof(AppSettings.VideoThreshold)
            or nameof(AppSettings.VideoDurationToleranceSeconds) or nameof(AppSettings.VideoColorTolerance))
        {
            OnPropertyChanged(nameof(ScanningHint));
            OnPropertyChanged(nameof(DuplicateComparisonSummary));
            OnPropertyChanged(nameof(PhotoComparisonSummary));
            OnPropertyChanged(nameof(VideoComparisonSummary));
            if (_allGroups.Count == 0) UpdateEmptyState();
        }
    }

    private void OnLocalizationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != "Item[]") return;

        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(FolderPickerSubtitle));
        OnPropertyChanged(nameof(ResultsSubtitle));
        OnPropertyChanged(nameof(ScanningTitle));
        OnPropertyChanged(nameof(ScanningHint));
        OnPropertyChanged(nameof(FoundLabel));
        OnPropertyChanged(nameof(ActiveSubtitle));
        OnPropertyChanged(nameof(ProgressPercentText));
        OnPropertyChanged(nameof(FoundText));
        OnPropertyChanged(nameof(TotalSizeText));
        OnPropertyChanged(nameof(SelectedSubText));
        OnPropertyChanged(nameof(SelectedSizeText));
        OnPropertyChanged(nameof(SelectionSummary));
        OnPropertyChanged(nameof(SortDirectionToolTip));
        OnPropertyChanged(nameof(DuplicateComparisonSummary));
        OnPropertyChanged(nameof(PhotoComparisonSummary));
        OnPropertyChanged(nameof(VideoComparisonSummary));

        foreach (OptionItem option in SortOptions) option.SetLabel(_localization[SortResourceKey((SortField)option.Value)]);
        foreach (OptionItem option in FilterOptions) option.SetLabel(_localization[FilterResourceKey((FileCategory)option.Value)]);
        foreach (GroupViewModel group in _allGroups) group.RefreshPresentation();
        _selectedFile?.RefreshPresentation();
        RefreshProgressText();
        UpdateEmptyState();
    }

    private static string SortResourceKey(SortField field) => field switch
    {
        SortField.AccessedTime => "SortAccessedTime",
        SortField.FileName => "SortFileName",
        SortField.FileSize => "SortFileSize",
        SortField.DuplicateCount => "SortNumberOfDuplicates",
        SortField.CreatedTime => "SortCreatedTime",
        SortField.ModifiedTime => "SortModifiedTime",
        SortField.Width => "SortWidth",
        _ => "SortHeight"
    };

    private static string FilterResourceKey(FileCategory category) => category switch
    {
        FileCategory.Documents => "FilterDocuments",
        FileCategory.Images => "FilterImages",
        FileCategory.Videos => "FilterVideos",
        FileCategory.Others => "FilterOthers",
        _ => "FilterAllFiles"
    };
}
