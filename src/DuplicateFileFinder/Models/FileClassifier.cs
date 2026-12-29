namespace DuplicateFileFinder.Models;

/// <summary>Classifies files by extension into display categories, icons and friendly type names.</summary>
public static class FileClassifier
{
    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".doc", ".docx", ".docm", ".dot", ".dotx", ".xls", ".xlsx", ".xlsm", ".xlt", ".xltx", ".csv",
        ".ppt", ".pptx", ".pptm", ".pot", ".potx", ".pps", ".ppsx", ".pdf", ".txt", ".text", ".md",
        ".rtf", ".odt", ".ods", ".odp", ".odg", ".epub", ".mobi", ".azw3", ".xps", ".oxps", ".tex",
        ".wps", ".wpd", ".pages", ".numbers", ".key", ".msg", ".eml", ".nfo"
    };

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".gif", ".bmp", ".dib", ".tif", ".tiff", ".webp",
        ".heic", ".heif", ".avif", ".ico", ".svg", ".psd", ".raw", ".cr2", ".cr3", ".nef", ".nrw",
        ".arw", ".srf", ".sr2", ".dng", ".orf", ".rw2", ".raf", ".pef", ".srw", ".x3f", ".jp2", ".j2k"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".mpg", ".mpeg", ".mpe",
        ".mts", ".m2ts", ".ts", ".3gp", ".3g2", ".vob", ".ogv", ".rm", ".rmvb", ".asf", ".divx",
        ".f4v", ".hevc", ".mxf", ".dv"
    };

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".flac", ".aac", ".ogg", ".oga", ".wma", ".m4a", ".m4b", ".opus", ".aiff",
        ".aif", ".mid", ".midi", ".amr", ".ape", ".mka"
    };

    private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".xz", ".zst", ".cab", ".iso", ".img",
        ".jar", ".war", ".apk", ".xpi", ".lz", ".lzma", ".wim", ".vhd", ".vhdx"
    };

    private static readonly HashSet<string> CodeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".js", ".mjs", ".cjs", ".ts", ".tsx", ".jsx", ".py", ".java", ".class", ".c", ".cc",
        ".cpp", ".cxx", ".h", ".hh", ".hpp", ".json", ".xml", ".yml", ".yaml", ".toml", ".html",
        ".htm", ".xhtml", ".css", ".scss", ".sass", ".less", ".sql", ".sh", ".bash", ".zsh", ".ps1",
        ".psm1", ".bat", ".cmd", ".vbs", ".go", ".rs", ".rb", ".php", ".kt", ".kts", ".swift",
        ".vb", ".fs", ".lua", ".pl", ".r", ".dart", ".csproj", ".vbproj", ".sln", ".props", ".targets",
        ".gradle", ".dockerfile", ".ini", ".cfg", ".conf", ".reg", ".xaml", ".editorconfig", ".ipynb"
    };

    private static readonly HashSet<string> ExecutableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".msi", ".msix", ".appx", ".dll", ".sys", ".com", ".scr", ".ocx", ".cpl", ".drv"
    };

    private static readonly HashSet<string> FontExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ttf", ".otf", ".ttc", ".woff", ".woff2", ".eot", ".fon"
    };

    private static readonly Dictionary<string, string> TypeNames = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "PNG Image", [".jpg"] = "JPEG Image", [".jpeg"] = "JPEG Image", [".jpe"] = "JPEG Image",
        [".jfif"] = "JPEG Image", [".gif"] = "GIF Image", [".bmp"] = "Bitmap Image", [".dib"] = "Bitmap Image",
        [".tif"] = "TIFF Image", [".tiff"] = "TIFF Image", [".webp"] = "WebP Image", [".heic"] = "HEIC Image",
        [".heif"] = "HEIF Image", [".avif"] = "AVIF Image", [".ico"] = "Icon", [".svg"] = "SVG Image",
        [".psd"] = "Photoshop Image", [".mp4"] = "MP4 Video", [".m4v"] = "M4V Video", [".mkv"] = "Matroska Video",
        [".avi"] = "AVI Video", [".mov"] = "QuickTime Video", [".wmv"] = "Windows Media Video",
        [".flv"] = "Flash Video", [".webm"] = "WebM Video", [".mpg"] = "MPEG Video", [".mpeg"] = "MPEG Video",
        [".mts"] = "AVCHD Video", [".m2ts"] = "AVCHD Video", [".ts"] = "MPEG Transport Stream",
        [".3gp"] = "3GP Video", [".3g2"] = "3G2 Video", [".vob"] = "DVD Video", [".ogv"] = "Ogg Video",
        [".rm"] = "RealMedia Video", [".rmvb"] = "RealMedia Video", [".asf"] = "Windows Media Video",
        [".pdf"] = "PDF Document", [".txt"] = "Text Document", [".text"] = "Text Document", [".md"] = "Markdown Document",
        [".rtf"] = "Rich Text Document", [".doc"] = "Microsoft Word Document", [".docx"] = "Microsoft Word Document",
        [".xls"] = "Microsoft Excel Worksheet", [".xlsx"] = "Microsoft Excel Worksheet",
        [".csv"] = "CSV Document", [".ppt"] = "Microsoft PowerPoint Presentation",
        [".pptx"] = "Microsoft PowerPoint Presentation", [".odt"] = "OpenDocument Text",
        [".ods"] = "OpenDocument Spreadsheet", [".odp"] = "OpenDocument Presentation", [".epub"] = "EPUB eBook",
        [".zip"] = "ZIP Archive", [".rar"] = "RAR Archive", [".7z"] = "7-Zip Archive", [".iso"] = "Disc Image",
        [".exe"] = "Application", [".msi"] = "Windows Installer Package", [".dll"] = "Application Extension",
        [".mp3"] = "MP3 Audio", [".wav"] = "WAV Audio", [".flac"] = "FLAC Audio", [".aac"] = "AAC Audio",
        [".ogg"] = "Ogg Audio", [".wma"] = "Windows Media Audio", [".m4a"] = "MPEG-4 Audio",
        [".json"] = "JSON File", [".xml"] = "XML Document", [".html"] = "HTML Document", [".htm"] = "HTML Document",
        [".js"] = "JavaScript File", [".ts"] = "TypeScript File", [".cs"] = "C# Source File", [".py"] = "Python Source File",
        [".ttf"] = "TrueType Font", [".otf"] = "OpenType Font", [".zipx"] = "ZIP Archive"
    };

    public static string NormalizeExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension)) return string.Empty;
        extension = extension.Trim();
        if (!extension.StartsWith('.')) extension = "." + extension;
        return extension.ToLowerInvariant();
    }

    public static FileCategory GetCategory(string? extension)
    {
        extension = NormalizeExtension(extension);
        if (extension.Length == 0) return FileCategory.Others;
        if (DocumentExtensions.Contains(extension)) return FileCategory.Documents;
        if (ImageExtensions.Contains(extension)) return FileCategory.Images;
        if (VideoExtensions.Contains(extension)) return FileCategory.Videos;
        return FileCategory.Others;
    }

    public static bool IsImageExtension(string? extension) => GetCategory(extension) == FileCategory.Images;

    public static bool IsVideoExtension(string? extension) => GetCategory(extension) == FileCategory.Videos;

    public static FileIconKind GetIconKind(string? extension)
    {
        extension = NormalizeExtension(extension);
        switch (extension)
        {
            case ".doc":
            case ".docx":
            case ".docm":
            case ".dot":
            case ".dotx":
                return FileIconKind.Word;
            case ".xls":
            case ".xlsx":
            case ".xlsm":
            case ".xlt":
            case ".xltx":
            case ".csv":
                return FileIconKind.Excel;
            case ".ppt":
            case ".pptx":
            case ".pptm":
            case ".pot":
            case ".potx":
            case ".pps":
            case ".ppsx":
                return FileIconKind.PowerPoint;
            case ".pdf":
                return FileIconKind.Pdf;
            case ".ttf":
            case ".otf":
            case ".ttc":
            case ".woff":
            case ".woff2":
            case ".eot":
            case ".fon":
                return FileIconKind.Font;
        }

        if (ImageExtensions.Contains(extension)) return FileIconKind.Image;
        if (VideoExtensions.Contains(extension)) return FileIconKind.Video;
        if (AudioExtensions.Contains(extension)) return FileIconKind.Audio;
        if (ArchiveExtensions.Contains(extension)) return FileIconKind.Archive;
        if (ExecutableExtensions.Contains(extension)) return FileIconKind.Executable;
        if (CodeExtensions.Contains(extension)) return FileIconKind.Code;
        if (DocumentExtensions.Contains(extension)) return FileIconKind.Text;
        return FileIconKind.Generic;
    }

    public static string GetTypeName(string? extension)
    {
        extension = NormalizeExtension(extension);
        if (extension.Length == 0) return "File";
        if (TypeNames.TryGetValue(extension, out var name)) return name;
        return $"{extension.TrimStart('.').ToUpperInvariant()} File";
    }
}
