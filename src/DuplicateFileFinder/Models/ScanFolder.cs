using DuplicateFileFinder.ViewModels;

namespace DuplicateFileFinder.Models;

/// <summary>A folder included in a scan.</summary>
public sealed class ScanFolder : ObservableObject
{
    private bool _includeSubfolders = true;

    public ScanFolder(string path, bool includeSubfolders = true)
    {
        Path = path;
        _includeSubfolders = includeSubfolders;
    }

    public string Path { get; }

    public bool IncludeSubfolders
    {
        get => _includeSubfolders;
        set => SetProperty(ref _includeSubfolders, value);
    }

    public override string ToString() => Path;
}
