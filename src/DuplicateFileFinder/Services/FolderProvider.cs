using System.IO;

namespace DuplicateFileFinder.Services;

/// <summary>Commonly accessed folders offered on the folder selection screen.</summary>
public static class FolderProvider
{
    public const string DocumentsKey = "documents";
    public const string DownloadsKey = "downloads";
    public const string MusicKey = "music";
    public const string PicturesKey = "pictures";
    public const string VideosKey = "videos";
    public const string PersonalKey = "personal";

    public static IReadOnlyList<KnownFolderDefinition> GetKnownFolders()
    {
        return
        [
            new(DocumentsKey, "Documents", GetFolder(Environment.SpecialFolder.MyDocuments, "Documents")),
            new(DownloadsKey, "Downloads", GetDownloadsFolder()),
            new(MusicKey, "Music", GetFolder(Environment.SpecialFolder.MyMusic, "Music")),
            new(PicturesKey, "Pictures", GetFolder(Environment.SpecialFolder.MyPictures, "Pictures")),
            new(VideosKey, "Videos", GetFolder(Environment.SpecialFolder.MyVideos, "Videos")),
            new(PersonalKey, "Personal folder", GetFolder(Environment.SpecialFolder.UserProfile, string.Empty))
        ];
    }

    private static string GetFolder(Environment.SpecialFolder folder, string fallbackName)
    {
        string path = Environment.GetFolderPath(folder);
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            path = fallbackName.Length == 0 ? profile : Path.Combine(profile, fallbackName);
        }
        return path;
    }

    private static string GetDownloadsFolder()
    {
        try
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string downloads = Path.Combine(profile, "Downloads");
            if (Directory.Exists(downloads)) return downloads;
        }
        catch
        {
            // ignored
        }
        return GetFolder(Environment.SpecialFolder.UserProfile, "Downloads");
    }
}

public sealed record KnownFolderDefinition(string Key, string Name, string Path);
