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
    private readonly List<GroupViewModel> _allGroups = new();
    private readonly Progress<ScanProgress> _progress;

    private CancellationTokenSource? _cts;
    private ScanPhase _phase = ScanPhase.SelectFolders;
    private string _progressStage = string.Empty;
    private string _progressDetail = string.Empty;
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
    private string _emptyTitle = string.Empty;
    private string _emptyMessage = string.Empty;

    public ModeSessionViewModel(
        ScanMode mode,
        AppSettings settings,
        DuplicateScanService duplicateService,
        PhotoScanService photoService,
        VideoScanService videoService,
        FileRemovalService removalService,
        IDialogService dialogs)
    {
        Mode = mode;
        _settings = settings;
        _duplicateService = duplicateService;
        _photoService = photoService;
        _videoService = videoService;
        _removalService = removalService;
        _dialogs = dialogs;
        _progress = new Progress<ScanProgress>(OnProgress);

        (Title, FolderPickerSubtitle, ResultsSubtitle, ScanningTitle, FoundLabel, ModeIconKey, TileKey) = mode switch
        {
            ScanMode.DuplicateFiles => (
                "Duplicate Files",
                "Add folders to find duplicate or similarly named files. Click \"Start Scan\" when ready.",
                "Select duplicate files to clean",
                "Scanning for duplicate files...",
                "DUPLICATES FOUND",
                "IcoFiles",
                "TileBlue"),
            ScanMode.SimilarPhotos => (
                "Similar Photos",
                "Add folders to find visually similar photos. Click \"Start Scan\" when ready.",
                "Select similar photos to delete",
                "Scanning for similar photos...",
                "FILES FOUND",
                "IcoImages",
                "TileGreen"),
            _ => (
                "Similar Videos",
                "Add folders to find visually similar videos. Click \"Start Scan\" when ready.",
                "Select similar videos to delete",
                "Scanning for similar videos...",
                "FILES FOUND",
                "IcoFilm",
                "TilePurple")
        };

        ModeIcon = IconResources.Get(ModeIconKey);

        SortOptions = BuildSortOptions(mode);
        _selectedSort = SortOptions.FirstOrDefault(o => (SortField)o.Value == SortField.AccessedTime) ?? SortOptions[0];
        FilterOptions =
        [
            new OptionItem("All Files", FileCategory.All),
            new OptionItem("Documents", FileCategory.Documents),
            new OptionItem("Images", FileCategory.Images),
            new OptionItem("Videos", FileCategory.Videos),
            new OptionItem("Others", FileCategory.Others)
        ];

        KnownFolders = new ObservableCollection<KnownFolderItem>(
            FolderProvider.GetKnownFolders().Select(d => new KnownFolderItem(d, KnownIconKey(d.Key))));

        _settings.PropertyChanged += OnSettingsChanged;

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
    public string Title { get; }
    public string FolderPickerSubtitle { get; }
    public string ResultsSubtitle { get; }
    public string ScanningTitle { get; }
    public string ScanningHint => Mode switch
    {
        ScanMode.DuplicateFiles => _settings.DuplicateMatchMode switch
        {
            DuplicateMatchMode.SameFileName => "Files are grouped by their file name (extension included), whatever their content.",
            DuplicateMatchMode.SameBaseName => "Files are grouped by their name without the extension, whatever the extension or content.",
            _ => "Files are compared by size and content hash to find exact copies."
        },
        ScanMode.SimilarPhotos => _settings.PhotoExactOnly
            ? "Only photos with byte-for-byte identical content are grouped in this scan."
            : "Each photo gets a visual signature that is compared with the others.",
        _ => _settings.VideoExactOnly
            ? "Only videos with byte-for-byte identical content are grouped in this scan."
            : "Key frames are extracted with FFmpeg and compared with the other videos."
    };
    public string FoundLabel { get; }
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

    public event Action<string>? ToastRequested;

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
    public string ProgressPercentText => $"{_progressPercent:0}%";

    // ------------------------------------------------------------------ statistics
    public int FilesFound => _foundCount;
    public long TotalSize => _totalSize;
    public int SelectedCount => _selectedCount;
    public long SelectedSize => _selectedSize;
    public string FoundText => Format.Count(_foundCount);
    public string TotalSizeText => Format.Bytes(_totalSize);
    public string SelectedSubText => $"{Format.Count(_selectedCount)} Selected";
    public string SelectedSizeText => $"{Format.Bytes(_selectedSize)} Selected";
    public string SelectionSummary => _selectedCount == 0
        ? "No files selected"
        : $"{Format.Count(_selectedCount)} file{(_selectedCount == 1 ? "" : "s")} selected  •  {Format.Bytes(_selectedSize)}";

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
    public string SortDirectionToolTip => _sortDescending ? "Sorted descending. Click to sort ascending." : "Sorted ascending. Click to sort descending.";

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

    public string BusyText { get => _busyText; private set => SetProperty(ref _busyText, value); }

    public string PrimaryActionText => _settings.PreferredRemovalMethod == RemovalMethod.Permanent ? "Delete Permanently" : "Clean";
    public bool IsPermanentRemoval => _settings.PreferredRemovalMethod == RemovalMethod.Permanent;
    public string PrimaryActionToolTip => IsPermanentRemoval
        ? "Permanently delete the selected files (overwritten on disk, cannot be undone)"
        : "Move the selected files to the Recycle Bin";
    public string RemovalHint => IsPermanentRemoval
        ? "Permanent delete overwrites the files on disk and cannot be undone."
        : "Cleaned files go to the Recycle Bin and can be restored if needed.";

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
        ProgressStage = progress.Stage;
        ProgressDetail = progress.Detail;
        ProgressIndeterminate = progress.IsIndeterminate;
        ProgressPercent = progress.IsIndeterminate ? 0 : progress.Percent;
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
            _dialogs.ShowMessage("No folders to scan", "The folders in the list no longer exist. Add a folder and try again.");
            return;
        }

        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        CancellationToken token = _cts.Token;

        ProgressStage = "Preparing scan";
        ProgressDetail = string.Empty;
        ProgressIndeterminate = true;
        ProgressPercent = 0;
        Phase = ScanPhase.Scanning;

        ScanOptions options = _settings.ToScanOptions();
        try
        {
            List<GroupData> data = Mode switch
            {
                ScanMode.DuplicateFiles => await _duplicateService.ScanAsync(specs, options, _progress, token),
                ScanMode.SimilarPhotos => await _photoService.ScanAsync(specs, options, _progress, token),
                _ => await _videoService.ScanAsync(specs, options, _progress, token)
            };

            token.ThrowIfCancellationRequested();
            LoadResults(data);
            Phase = ScanPhase.Results;
        }
        catch (OperationCanceledException)
        {
            // Return to wherever the user came from; keep previous results if there are any.
            Phase = _allGroups.Count > 0 ? ScanPhase.Results : ScanPhase.SelectFolders;
        }
        catch (VideoToolsMissingException ex)
        {
            Phase = _allGroups.Count > 0 ? ScanPhase.Results : ScanPhase.SelectFolders;
            _dialogs.ShowMessage("FFmpeg is required for Similar Videos", ex.Message,
                "After installing FFmpeg, restart the app or enter the FFmpeg folder in Settings.", danger: false);
        }
        catch (Exception ex)
        {
            Phase = _allGroups.Count > 0 ? ScanPhase.Results : ScanPhase.SelectFolders;
            _dialogs.ShowMessage($"Could not complete the {Title.ToLowerInvariant()} scan", "An unexpected error occurred while scanning.", ex.Message, danger: true);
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
            var group = new GroupViewModel(groupData.Files, groupData.Best, Mode, expanded);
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

    private static IReadOnlyList<OptionItem> BuildSortOptions(ScanMode mode)
    {
        var options = new List<OptionItem>
        {
            new("Accessed Time", SortField.AccessedTime),
            new("File Name", SortField.FileName),
            new("File Size", SortField.FileSize)
        };
        if (mode == ScanMode.DuplicateFiles)
        {
            options.Add(new OptionItem("Number of Duplicates", SortField.DuplicateCount));
        }
        options.Add(new OptionItem("Created Time", SortField.CreatedTime));
        options.Add(new OptionItem("Modified Time", SortField.ModifiedTime));
        if (mode != ScanMode.DuplicateFiles)
        {
            options.Add(new OptionItem("Width", SortField.Width));
            options.Add(new OptionItem("Height", SortField.Height));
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
                    DuplicateMatchMode.SameFileName => ("No files with matching names found",
                        "No two files share the same name in the selected folders. Try adding more folders, or switch to \"Same name, any extension\" or \"Same content\"."),
                    DuplicateMatchMode.SameBaseName => ("No files with matching base names found",
                        "No two files share the same name (ignoring the extension) in the selected folders. Try adding more folders or switching the comparison option."),
                    _ => ("No duplicate files found",
                        "Every file in the selected folders is unique. Try adding more folders, lowering the minimum file size in Settings, or switching the comparison option.")
                },
                ScanMode.SimilarPhotos => _settings.PhotoExactOnly
                    ? ("No identical photos found",
                        "No two photos have byte-for-byte identical content. Try another match level (Slightly, Somewhat or Very similar) or add more folders.")
                    : ("No similar photos found",
                        "Try adding more folders or choosing a looser match level (Slightly or Somewhat similar)."),
                _ => _settings.VideoExactOnly
                    ? ("No identical videos found",
                        "No two videos have byte-for-byte identical content. Try another match level (Slightly, Somewhat or Very similar) or add more folders.")
                    : ("No similar videos found",
                        "Try adding more folders or choosing a looser match level (Slightly or Somewhat similar).")
            };
        }
        else if (Groups.Count == 0)
        {
            (EmptyTitle, EmptyMessage) = ("No duplicates match this filter",
                "Choose another file type under Filter, or select \"All Files\" to see every group.");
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
        BusyText = "Confirming removal...";
        try
        {
            bool confirmed = permanent
                ? _dialogs.Confirm(
                    "Delete selected files permanently?",
                    "The selected files will be overwritten on disk and then deleted. This cannot be undone.",
                    $"Files: {selected.Count:N0}\nSpace to be freed: {Format.Bytes(size)}",
                    "Delete Permanently", "Cancel", danger: true)
                : _dialogs.Confirm(
                    "Clean selected files?",
                    "The selected files will be moved to the Recycle Bin. You can restore them from there if you change your mind.",
                    $"Files: {selected.Count:N0}\nSpace to be reclaimed: {Format.Bytes(size)}",
                    "Clean", "Cancel", danger: false);
            if (!confirmed) return;

            BusyText = permanent ? "Deleting selected files..." : "Moving selected files to the Recycle Bin...";
            await ExecuteRemovalCoreAsync(selected, method);
        }
        finally
        {
            IsRemoving = false;
            BusyText = string.Empty;
        }
    }

    private async Task ExecuteRemovalCoreAsync(List<FileItem> files, RemovalMethod method)
    {
        RemovalOutcome outcome = await _removalService.RemoveAsync(
            files,
            method,
            _settings.OverwritePasses,
            (index, total, _) =>
            {
                BusyText = method == RemovalMethod.Permanent
                    ? $"Deleting file {index} of {total}..."
                    : $"Moving file {index} of {total} to the Recycle Bin...";
            });

        ApplyRemovalOutcome(outcome);

        if (outcome.RemovedPaths.Count > 0)
        {
            string action = method == RemovalMethod.Permanent ? "Deleted" : "Moved to the Recycle Bin";
            ToastRequested?.Invoke($"{action}: {Format.Count(outcome.RemovedPaths.Count)} file{(outcome.RemovedPaths.Count == 1 ? "" : "s")} ({Format.Bytes(outcome.FreedBytes)})");
        }

        if (outcome.Errors.Count > 0)
        {
            string details = string.Join("\n", outcome.Errors.Take(6).Select(e => $"{Path.GetFileName(e.Path)}: {e.Message}"));
            if (outcome.Errors.Count > 6) details += $"\n… and {outcome.Errors.Count - 6} more";
            _dialogs.ShowMessage(
                outcome.RemovedPaths.Count > 0 ? "Some files could not be removed" : "The files could not be removed",
                $"{Format.Count(outcome.Errors.Count)} file{(outcome.Errors.Count == 1 ? "" : "s")} could not be removed.",
                details,
                danger: true);
        }
    }

    /// <summary>Context menu action: confirms before moving a single file to the Recycle Bin.</summary>
    public async Task MoveFileToRecycleBinAsync(FileItem file)
    {
        if (IsRemoving) return;
        IsRemoving = true;
        BusyText = "Confirming removal...";
        try
        {
            bool confirmed = _dialogs.Confirm(
                "Move this file to the Recycle Bin?",
                $"\"{file.Name}\" will be moved to the Recycle Bin. You can restore it from there if you change your mind.",
                $"Size: {Format.Bytes(file.Size)}",
                "Move to Recycle Bin", "Cancel", danger: false);
            if (!confirmed) return;

            BusyText = "Moving the file to the Recycle Bin...";
            RemovalOutcome outcome = await _removalService.RemoveAsync([file], RemovalMethod.RecycleBin, 1);
            ApplyRemovalOutcome(outcome);
            if (outcome.RemovedPaths.Count > 0)
                ToastRequested?.Invoke($"Moved \"{file.Name}\" to the Recycle Bin ({Format.Bytes(file.Size)})");
            if (outcome.Errors.Count > 0)
                _dialogs.ShowMessage("Could not move the file", $"\"{file.Name}\" could not be moved to the Recycle Bin.", outcome.Errors[0].Message, danger: true);
        }
        finally
        {
            IsRemoving = false;
            BusyText = string.Empty;
        }
    }

    /// <summary>Context menu action: overwrites and permanently deletes a single file after confirmation.</summary>
    public async Task DeleteFilePermanentlyAsync(FileItem file)
    {
        if (IsRemoving) return;
        IsRemoving = true;
        BusyText = "Confirming removal...";
        try
        {
            bool confirmed = _dialogs.Confirm(
                "Delete this file permanently?",
                $"\"{file.Name}\" will be overwritten on disk and then deleted. This cannot be undone.",
                $"Size: {Format.Bytes(file.Size)}",
                "Delete Permanently", "Cancel", danger: true);
            if (!confirmed) return;

            BusyText = "Deleting selected files...";
            await ExecuteRemovalCoreAsync([file], RemovalMethod.Permanent);
        }
        finally
        {
            IsRemoving = false;
            BusyText = string.Empty;
        }
    }

    private void ApplyRemovalOutcome(RemovalOutcome outcome)
    {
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
            var replacement = new GroupViewModel(survivors, best, Mode, wasExpanded);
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
            or nameof(AppSettings.VideoThreshold))
        {
            OnPropertyChanged(nameof(ScanningHint));
            if (_allGroups.Count == 0) UpdateEmptyState();
        }
    }
}
