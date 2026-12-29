using System.IO;
using System.Windows.Media;
using DuplicateFileFinder.Services;
using DuplicateFileFinder.ViewModels;

namespace DuplicateFileFinder.Models;

/// <summary>One file taking part in a duplicate or similarity group.</summary>
public sealed class FileItem : ObservableObject
{
    private bool _isSelected;
    private bool _isActive;
    private ImageSource? _thumbnail;
    private ImageSource? _preview;
    private bool _thumbnailRequested;
    private bool _previewRequested;
    private LocalizationService? _localization;

    public string Path { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Folder { get; init; } = string.Empty;
    public long Size { get; init; }
    public DateTime Created { get; init; }
    public DateTime Modified { get; init; }
    public DateTime Accessed { get; init; }
    public string Extension { get; init; } = string.Empty;
    public FileCategory Category { get; init; }
    public FileIconKind IconKind { get; init; }
    public string TypeName { get; init; } = string.Empty;

    // Populated by the similarity scanners.
    public int Width { get; set; }
    public int Height { get; set; }
    public int ColorDepth { get; set; }
    public TimeSpan Duration { get; set; }
    public double FrameRate { get; set; }
    public string? Codec { get; set; }

    /// <summary>Scanner specific signature (hashes).</summary>
    public object? Signature { get; set; }

    /// <summary>True for the copy the app recommends keeping.</summary>
    public bool IsBest { get; set; }

    /// <summary>Checked for removal by the user.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>True when this file is the one shown in the detail pane (similar photos/videos).</summary>
    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }

    /// <summary>Small thumbnail, loaded lazily when a binding first requests it.</summary>
    public ImageSource? Thumbnail
    {
        get
        {
            if (!_thumbnailRequested && SupportsPreview)
            {
                _thumbnailRequested = true;
                ThumbnailService.Request(this, preview: false);
            }
            return _thumbnail;
        }
    }

    /// <summary>Larger preview for the details pane, loaded lazily.</summary>
    public ImageSource? Preview
    {
        get
        {
            if (!_previewRequested && SupportsPreview)
            {
                _previewRequested = true;
                ThumbnailService.Request(this, preview: true);
            }
            return _preview;
        }
    }

    public bool SupportsPreview => Category is FileCategory.Images or FileCategory.Videos && File.Exists(Path);
    public bool IsImage => Category == FileCategory.Images;
    public bool IsVideo => Category == FileCategory.Videos;

    internal void ApplyThumbnail(ImageSource? image)
    {
        _thumbnail = image;
        OnPropertyChanged(nameof(Thumbnail));
    }

    internal void ApplyPreview(ImageSource? image)
    {
        _preview = image;
        OnPropertyChanged(nameof(Preview));
    }

    public string SizeText => Format.Bytes(Size, _localization?.Culture);
    public string ModifiedText => Format.DateTimeShort(Modified, _localization?.Culture);
    public string CreatedText => Format.DateTimeShort(Created, _localization?.Culture);
    public string AccessedText => Format.DateTimeShort(Accessed, _localization?.Culture);
    public string FolderDisplay => Folder;
    public string DurationText => Duration > TimeSpan.Zero ? Format.Duration(Duration) : string.Empty;
    public string DimensionsText => Width > 0 && Height > 0 ? $"{Width}x{Height}" : "—";
    public string BitDepthText => ColorDepth > 0
        ? _localization?.Format("BitDepthValue", ColorDepth) ?? $"{ColorDepth}-bit Color"
        : "—";
    public string FrameRateText => FrameRate > 0
        ? _localization?.Format("FrameRateValue", FrameRate) ?? $"{FrameRate:0.##} fps"
        : "—";

    public void RefreshPresentation()
    {
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(ModifiedText));
        OnPropertyChanged(nameof(CreatedText));
        OnPropertyChanged(nameof(AccessedText));
        OnPropertyChanged(nameof(DurationText));
        OnPropertyChanged(nameof(DimensionsText));
        OnPropertyChanged(nameof(BitDepthText));
        OnPropertyChanged(nameof(FrameRateText));
        OnPropertyChanged(nameof(MetaText));
    }

    internal void SetLocalization(LocalizationService localization)
    {
        _localization = localization;
        RefreshPresentation();
    }

    /// <summary>Compact meta used in the file rows of similar photos/videos.</summary>
    public string MetaText
    {
        get
        {
            if (Category == FileCategory.Images && Width > 0 && Height > 0)
                return ColorDepth > 0 ? $"{Width}x{Height}x{ColorDepth}b" : $"{Width}x{Height}";
            if (Category == FileCategory.Videos)
            {
                if (Duration > TimeSpan.Zero) return Format.Duration(Duration);
                if (Width > 0 && Height > 0) return $"{Width}x{Height}";
            }
            return string.Empty;
        }
    }

    public static FileItem FromFileInfo(FileInfo file)
    {
        string extension = FileClassifier.NormalizeExtension(file.Extension);
        return new FileItem
        {
            Path = file.FullName,
            Name = file.Name,
            Folder = file.DirectoryName ?? string.Empty,
            Size = file.Length,
            Created = file.CreationTime,
            Modified = file.LastWriteTime,
            Accessed = file.LastAccessTime,
            Extension = extension,
            Category = FileClassifier.GetCategory(extension),
            IconKind = FileClassifier.GetIconKind(extension),
            TypeName = FileClassifier.GetTypeName(extension)
        };
    }

    public static FileItem FromPath(string path)
    {
        var info = new FileInfo(path);
        return FromFileInfo(info);
    }

    public override string ToString() => Path;
}
