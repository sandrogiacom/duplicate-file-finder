using System.IO;

namespace DuplicateFileFinder.Services;

/// <summary>Enumerates files from the selected folders, skipping reparse points and duplicates.</summary>
public static class FileEnumerator
{
    /// <summary>
    /// Returns the full paths of all files under the given folders. Inaccessible folders and files
    /// are skipped silently. When a folder overlaps another one, each file is returned only once.
    /// </summary>
    public static List<string> EnumerateFiles(
        IEnumerable<FolderSpec> folders,
        bool includeHiddenAndSystem,
        CancellationToken cancellationToken,
        Action<int>? onProgress = null)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();

        foreach (var folder in folders)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(folder.Path) || !Directory.Exists(folder.Path)) continue;

            var options = new EnumerationOptions
            {
                RecurseSubdirectories = folder.IncludeSubfolders,
                IgnoreInaccessible = true,
                ReturnSpecialDirectories = false,
                MatchType = MatchType.Simple,
                AttributesToSkip = includeHiddenAndSystem
                    ? FileAttributes.ReparsePoint
                    : FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System
            };

            IEnumerator<string>? enumerator = null;
            try
            {
                enumerator = Directory.EnumerateFiles(folder.Path, "*", options).GetEnumerator();
            }
            catch
            {
                // Folder vanished or access denied: ignore it.
            }

            if (enumerator is null) continue;
            using (enumerator)
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    bool moved;
                    try
                    {
                        moved = enumerator.MoveNext();
                    }
                    catch
                    {
                        break;
                    }
                    if (!moved) break;

                    string current = enumerator.Current;
                    if (seen.Add(current))
                    {
                        files.Add(current);
                        if ((files.Count & 511) == 0)
                        {
                            onProgress?.Invoke(files.Count);
                            cancellationToken.ThrowIfCancellationRequested();
                        }
                    }
                }
            }
        }

        onProgress?.Invoke(files.Count);
        return files;
    }
}
