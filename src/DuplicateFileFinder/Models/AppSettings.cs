using System.Text.Json.Serialization;

namespace DuplicateFileFinder.Models;

/// <summary>User preferences persisted between sessions.</summary>
public sealed class AppSettings : ViewModels.ObservableObject
{
    private AppTheme _theme = AppTheme.System;
    private int _minimumFileSizeKb = 1;
    private bool _includeHiddenFiles;
    private RemovalMethod _preferredRemovalMethod = RemovalMethod.RecycleBin;
    private bool _confirmBeforeCleaning = true;
    private int _overwritePasses = 1;
    private DuplicateMatchMode _duplicateMatchMode = DuplicateMatchMode.SameContent;
    private int _photoThreshold = ComparisonPresets.SlightlyThreshold;
    private int _photoColorTolerance = 24;
    private bool _photoExactOnly;
    private int _videoThreshold = ComparisonPresets.SomewhatThreshold;
    private int _videoColorTolerance = 24;
    private int _videoDurationToleranceSeconds = ComparisonPresets.SomewhatDurationTolerance;
    private bool _videoExactOnly;
    private string _ffmpegFolder = string.Empty;
    private string? _uiLanguage;

    /// <summary>Theme: System, Light or Dark.</summary>
    public AppTheme Theme
    {
        get => _theme;
        set => SetProperty(ref _theme, value);
    }

    /// <summary>Files smaller than this are ignored by the duplicate file scan.</summary>
    public int MinimumFileSizeKb
    {
        get => _minimumFileSizeKb;
        set => SetProperty(ref _minimumFileSizeKb, Math.Clamp(value, 0, 1_048_576));
    }

    /// <summary>Include hidden and system files in scans.</summary>
    public bool IncludeHiddenFiles
    {
        get => _includeHiddenFiles;
        set => SetProperty(ref _includeHiddenFiles, value);
    }

    /// <summary>Removal method preselected in the results toolbar.</summary>
    public RemovalMethod PreferredRemovalMethod
    {
        get => _preferredRemovalMethod;
        set
        {
            if (SetProperty(ref _preferredRemovalMethod, value))
            {
                OnPropertyChanged(nameof(IsRecyclePreferred));
                OnPropertyChanged(nameof(IsPermanentPreferred));
            }
        }
    }

    [JsonIgnore]
    public bool IsRecyclePreferred => PreferredRemovalMethod == RemovalMethod.RecycleBin;

    [JsonIgnore]
    public bool IsPermanentPreferred => PreferredRemovalMethod == RemovalMethod.Permanent;

    /// <summary>Legacy persisted setting retained for compatibility; removal confirmation is always required.</summary>
    public bool ConfirmBeforeCleaning
    {
        get => _confirmBeforeCleaning;
        set => SetProperty(ref _confirmBeforeCleaning, value);
    }

    /// <summary>Number of overwrite passes used for permanent (shredded) deletion.</summary>
    public int OverwritePasses
    {
        get => _overwritePasses;
        set => SetProperty(ref _overwritePasses, Math.Clamp(value, 1, 3));
    }

    /// <summary>How Duplicate Files decides that two files belong together.</summary>
    public DuplicateMatchMode DuplicateMatchMode
    {
        get => _duplicateMatchMode;
        set
        {
            if (!Enum.IsDefined(value)) return;
            if (SetProperty(ref _duplicateMatchMode, value))
            {
                OnPropertyChanged(nameof(DuplicateComparisonSummary));
            }
        }
    }

    [JsonIgnore]
    public string DuplicateComparisonSummary => ComparisonPresets.DescribeDuplicate(DuplicateMatchMode);

    /// <summary>Perceptual hash distance (0..20) under which two photos are considered similar. Lower is stricter.</summary>
    public int PhotoThreshold
    {
        get => _photoThreshold;
        set
        {
            if (!SetProperty(ref _photoThreshold, Math.Clamp(value, 0, 20))) return;
            if (_photoExactOnly) ClearPhotoExact();
            OnPropertyChanged(nameof(PhotoMatchLevel));
            OnPropertyChanged(nameof(PhotoComparisonSummary));
        }
    }

    /// <summary>Average RGB tolerance (0..96) for photo similarity. 0 disables the color check.</summary>
    public int PhotoColorTolerance
    {
        get => _photoColorTolerance;
        set
        {
            if (!SetProperty(ref _photoColorTolerance, Math.Clamp(value, 0, 96))) return;
            OnPropertyChanged(nameof(PhotoComparisonSummary));
        }
    }

    /// <summary>When true, Similar Photos only groups byte-for-byte identical files (the "Identical" level).</summary>
    public bool PhotoExactOnly
    {
        get => _photoExactOnly;
        set
        {
            if (!SetProperty(ref _photoExactOnly, value)) return;
            OnPropertyChanged(nameof(PhotoMatchLevel));
            OnPropertyChanged(nameof(IsPhotoSimilarityEnabled));
            OnPropertyChanged(nameof(PhotoComparisonSummary));
        }
    }

    /// <summary>
    /// Named comparison level for photos: Slightly, Somewhat, Very similar, Identical or Custom.
    /// Setting a named level updates the fine-tuning thresholds accordingly.
    /// </summary>
    [JsonIgnore]
    public ComparisonLevel PhotoMatchLevel
    {
        get => _photoExactOnly ? ComparisonLevel.Identical : ComparisonPresets.LevelForThreshold(_photoThreshold);
        set
        {
            if (value == ComparisonLevel.Custom || !Enum.IsDefined(value)) return;
            if (value == ComparisonLevel.Identical)
            {
                PhotoExactOnly = true;
                return;
            }

            // Leaving Identical must not leave the threshold on a stale value.
            ClearPhotoExact();
            PhotoThreshold = ComparisonPresets.ThresholdFor(value);
            OnPropertyChanged(nameof(PhotoMatchLevel));
        }
    }

    [JsonIgnore]
    public bool IsPhotoSimilarityEnabled => !_photoExactOnly;

    [JsonIgnore]
    public string PhotoComparisonSummary => ComparisonPresets.DescribePhoto(PhotoMatchLevel, _photoThreshold, _photoColorTolerance);

    private void ClearPhotoExact()
    {
        if (!_photoExactOnly) return;
        _photoExactOnly = false;
        OnPropertyChanged(nameof(PhotoExactOnly));
        OnPropertyChanged(nameof(IsPhotoSimilarityEnabled));
        OnPropertyChanged(nameof(PhotoMatchLevel));
        OnPropertyChanged(nameof(PhotoComparisonSummary));
    }

    /// <summary>Average frame hash distance (0..20) under which two videos are considered similar.</summary>
    public int VideoThreshold
    {
        get => _videoThreshold;
        set
        {
            if (!SetProperty(ref _videoThreshold, Math.Clamp(value, 0, 20))) return;
            if (_videoExactOnly) ClearVideoExact();
            OnPropertyChanged(nameof(VideoMatchLevel));
            OnPropertyChanged(nameof(VideoComparisonSummary));
        }
    }

    /// <summary>Average RGB tolerance (0..96) for video frames. 0 disables the color check.</summary>
    public int VideoColorTolerance
    {
        get => _videoColorTolerance;
        set
        {
            if (!SetProperty(ref _videoColorTolerance, Math.Clamp(value, 0, 96))) return;
            OnPropertyChanged(nameof(VideoComparisonSummary));
        }
    }

    /// <summary>Allowed difference in length (seconds) between two similar videos.</summary>
    public int VideoDurationToleranceSeconds
    {
        get => _videoDurationToleranceSeconds;
        set
        {
            if (!SetProperty(ref _videoDurationToleranceSeconds, Math.Clamp(value, 0, 60))) return;
            if (_videoExactOnly) ClearVideoExact();
            OnPropertyChanged(nameof(VideoMatchLevel));
            OnPropertyChanged(nameof(VideoDurationToleranceText));
            OnPropertyChanged(nameof(VideoComparisonSummary));
        }
    }

    [JsonIgnore]
    public string VideoDurationToleranceText => $"±{_videoDurationToleranceSeconds} s";

    /// <summary>When true, Similar Videos only groups byte-for-byte identical files (the "Identical" level).</summary>
    public bool VideoExactOnly
    {
        get => _videoExactOnly;
        set
        {
            if (!SetProperty(ref _videoExactOnly, value)) return;
            OnPropertyChanged(nameof(VideoMatchLevel));
            OnPropertyChanged(nameof(IsVideoSimilarityEnabled));
            OnPropertyChanged(nameof(VideoComparisonSummary));
        }
    }

    /// <summary>
    /// Named comparison level for videos: Slightly, Somewhat, Very similar, Identical or Custom.
    /// Setting a named level updates the fine-tuning thresholds and the duration tolerance.
    /// </summary>
    [JsonIgnore]
    public ComparisonLevel VideoMatchLevel
    {
        get => _videoExactOnly ? ComparisonLevel.Identical : ComparisonPresets.VideoLevelFor(_videoThreshold, _videoDurationToleranceSeconds);
        set
        {
            if (value == ComparisonLevel.Custom || !Enum.IsDefined(value)) return;
            if (value == ComparisonLevel.Identical)
            {
                VideoExactOnly = true;
                return;
            }

            ClearVideoExact();
            VideoThreshold = ComparisonPresets.ThresholdFor(value);
            VideoDurationToleranceSeconds = ComparisonPresets.DurationToleranceFor(value);
            OnPropertyChanged(nameof(VideoMatchLevel));
        }
    }

    [JsonIgnore]
    public bool IsVideoSimilarityEnabled => !_videoExactOnly;

    [JsonIgnore]
    public string VideoComparisonSummary => ComparisonPresets.DescribeVideo(VideoMatchLevel, _videoThreshold, _videoDurationToleranceSeconds, _videoColorTolerance);

    private void ClearVideoExact()
    {
        if (!_videoExactOnly) return;
        _videoExactOnly = false;
        OnPropertyChanged(nameof(VideoExactOnly));
        OnPropertyChanged(nameof(IsVideoSimilarityEnabled));
        OnPropertyChanged(nameof(VideoMatchLevel));
        OnPropertyChanged(nameof(VideoComparisonSummary));
    }

    /// <summary>Optional folder containing ffmpeg.exe and ffprobe.exe. Empty = search PATH.</summary>
    public string FfmpegFolder
    {
        get => _ffmpegFolder;
        set => SetProperty(ref _ffmpegFolder, value?.Trim() ?? string.Empty);
    }

    /// <summary>Explicit interface language; null follows the Windows display language.</summary>
    public string? UiLanguage
    {
        get => _uiLanguage;
        set
        {
            string? normalized = value?.Trim().ToLowerInvariant() switch
            {
                "pt-br" => "pt-BR",
                "en-us" => "en-US",
                _ => null
            };
            SetProperty(ref _uiLanguage, normalized);
        }
    }

    public void ResetToDefaults()
    {
        UiLanguage = null;
        Theme = AppTheme.System;
        MinimumFileSizeKb = 1;
        IncludeHiddenFiles = false;
        PreferredRemovalMethod = RemovalMethod.RecycleBin;
        ConfirmBeforeCleaning = true;
        OverwritePasses = 1;
        DuplicateMatchMode = DuplicateMatchMode.SameContent;
        PhotoExactOnly = false;
        PhotoThreshold = ComparisonPresets.SlightlyThreshold;
        PhotoColorTolerance = 24;
        VideoExactOnly = false;
        VideoThreshold = ComparisonPresets.SomewhatThreshold;
        VideoColorTolerance = 24;
        VideoDurationToleranceSeconds = ComparisonPresets.SomewhatDurationTolerance;
        FfmpegFolder = string.Empty;
    }

    /// <summary>Immutable snapshot passed to background scans.</summary>
    public ScanOptions ToScanOptions() => new()
    {
        MinimumDuplicateBytes = (long)MinimumFileSizeKb * 1024L,
        IncludeHiddenFiles = IncludeHiddenFiles,
        DuplicateMatchMode = DuplicateMatchMode,
        PhotoExactMatch = PhotoExactOnly,
        PhotoThreshold = PhotoThreshold,
        PhotoColorTolerance = PhotoColorTolerance,
        VideoExactMatch = VideoExactOnly,
        VideoThreshold = VideoThreshold,
        VideoColorTolerance = VideoColorTolerance,
        VideoDurationToleranceSeconds = VideoDurationToleranceSeconds,
        FfmpegFolder = FfmpegFolder
    };
}

/// <summary>Thread-safe copy of the settings used while scanning.</summary>
public sealed record ScanOptions
{
    public long MinimumDuplicateBytes { get; init; }
    public bool IncludeHiddenFiles { get; init; }
    public DuplicateMatchMode DuplicateMatchMode { get; init; } = DuplicateMatchMode.SameContent;
    public bool PhotoExactMatch { get; init; }
    public int PhotoThreshold { get; init; } = ComparisonPresets.SlightlyThreshold;
    public int PhotoColorTolerance { get; init; } = 24;
    public bool VideoExactMatch { get; init; }
    public int VideoThreshold { get; init; } = ComparisonPresets.SomewhatThreshold;
    public int VideoColorTolerance { get; init; } = 24;
    public double VideoDurationToleranceSeconds { get; init; } = ComparisonPresets.SomewhatDurationTolerance;
    public string FfmpegFolder { get; init; } = string.Empty;
}
