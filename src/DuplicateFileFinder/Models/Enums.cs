namespace DuplicateFileFinder.Models;

public enum ScanMode
{
    DuplicateFiles,
    SimilarPhotos,
    SimilarVideos
}

public enum ScanPhase
{
    SelectFolders,
    Scanning,
    Results
}

public enum FileCategory
{
    All,
    Documents,
    Images,
    Videos,
    Others
}

public enum FileIconKind
{
    Generic,
    Text,
    Image,
    Video,
    Audio,
    Archive,
    Code,
    Pdf,
    Word,
    Excel,
    PowerPoint,
    Font,
    Executable
}

public enum SortField
{
    AccessedTime,
    FileName,
    FileSize,
    DuplicateCount,
    CreatedTime,
    ModifiedTime,
    Width,
    Height
}

public enum RemovalMethod
{
    RecycleBin,
    Permanent
}

/// <summary>Named similarity levels, from more permissive visual matching to exact byte-for-byte comparison.</summary>
public enum ComparisonLevel
{
    SlightlySimilar,
    SomewhatSimilar,
    VerySimilar,
    Identical,
    Custom
}

/// <summary>How the Duplicate Files mode decides that two files belong to the same group.</summary>
public enum DuplicateMatchMode
{
    SameContent,
    SameFileName,
    SameBaseName
}

public enum AppTheme
{
    System,
    Light,
    Dark
}

public enum AppPage
{
    Home,
    Duplicates,
    Photos,
    Videos,
    Settings,
    Help
}
