using System.IO;
using DuplicateFileFinder.Models;

namespace DuplicateFileFinder.Services;

/// <summary>
/// Finds duplicate or similarly named files. In the default "Same content" mode files are grouped
/// by size first, then compared with a quick prefix hash and finally with a full SHA-256 hash so
/// only true duplicates are reported. The other modes group files by their file name or by their
/// name without the extension, which finds edited copies kept under the same name.
/// </summary>
public sealed class DuplicateScanService
{
    public Task<List<GroupData>> ScanAsync(
        IReadOnlyList<FolderSpec> folders,
        ScanOptions options,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        return Task.Run(() => Scan(folders, options, progress, cancellationToken), cancellationToken);
    }

    private static List<GroupData> Scan(
        IReadOnlyList<FolderSpec> folders,
        ScanOptions options,
        IProgress<ScanProgress>? progress,
        CancellationToken ct)
    {
        var reporter = new ProgressReporter(progress);
        reporter.Report("ProgressStageLookingForFiles", 0, "ProgressScanningSelectedFolders", indeterminate: true, force: true);

        var paths = FileEnumerator.EnumerateFiles(
            folders,
            options.IncludeHiddenFiles,
            ct,
            count => reporter.Report("ProgressStageLookingForFiles", 0, "ProgressFilesFound", [count], indeterminate: true));

        reporter.Report("ProgressStageLookingForFiles", 0, "ProgressFilesFound", [paths.Count], indeterminate: true, force: true);
        ct.ThrowIfCancellationRequested();

        if (options.DuplicateMatchMode != DuplicateMatchMode.SameContent)
            return ScanByName(paths, options, ct, reporter);

        // Step 1: group by file size. Only files that share their size with another file can be duplicates.
        long minimumSize = Math.Max(1, options.MinimumDuplicateBytes);
        var bySize = new Dictionary<long, List<string>>();
        int index = 0;
        foreach (string path in paths)
        {
            if ((++index & 1023) == 0)
            {
                ct.ThrowIfCancellationRequested();
                reporter.Report("ProgressStageComparingFileSizes", 2, "ProgressMeasuringFiles", [index, paths.Count]);
            }

            try
            {
                var info = new FileInfo(path);
                long length = info.Length;
                if (length < minimumSize) continue;
                if (!bySize.TryGetValue(length, out var list))
                {
                    list = new List<string>(2);
                    bySize[length] = list;
                }
                list.Add(path);
            }
            catch
            {
                // The file may have been removed or locked; skip it.
            }
        }

        var candidates = new List<Candidate>(bySize.Count * 2);
        foreach (var pair in bySize)
        {
            if (pair.Value.Count < 2) continue;
            foreach (string path in pair.Value) candidates.Add(new Candidate(path, pair.Key));
        }
        bySize.Clear();

        if (candidates.Count == 0)
        {
            reporter.Report("ProgressStageFinishingUp", 100, "ProgressNoFilesWithMatchingSizes", force: true);
            return [];
        }

        reporter.Report("ProgressStageComparingFileContents", 5, "ProgressFilesWithMatchingSize", [candidates.Count], force: true);

        // Step 2: quick hash of the first 16 KB.
        int total = candidates.Count;
        var quickHashes = new string?[total];
        int processed = 0;
        int degree = Math.Clamp(Environment.ProcessorCount, 2, 8);
        Parallel.For(0, total, new ParallelOptions { MaxDegreeOfParallelism = degree, CancellationToken = ct }, i =>
        {
            try
            {
                quickHashes[i] = Hashing.QuickHash(candidates[i].Path, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                quickHashes[i] = null;
            }

            int done = Interlocked.Increment(ref processed);
            reporter.Report("ProgressStageComparingFileContents", 5 + 30.0 * done / total, "ProgressCheckingCandidateFiles", [done, total]);
        });

        var byQuick = new Dictionary<(long Size, string Hash), List<int>>();
        for (int i = 0; i < total; i++)
        {
            string? hash = quickHashes[i];
            if (hash is null) continue;
            var key = (candidates[i].Size, hash);
            if (!byQuick.TryGetValue(key, out var list))
            {
                list = new List<int>(2);
                byQuick[key] = list;
            }
            list.Add(i);
        }

        var quickGroups = byQuick.Where(pair => pair.Value.Count > 1).ToList();
        byQuick.Clear();
        quickHashes = null;

        // Step 3: full hash for files larger than the quick-hash window whose prefix matched.
        var needFull = new List<int>();
        foreach (var group in quickGroups)
        {
            if (group.Key.Size > Hashing.QuickHashBytes) needFull.AddRange(group.Value);
        }

        var fullHashes = new string?[total];
        if (needFull.Count > 0)
        {
            int fullTotal = needFull.Count;
            int fullDone = 0;
            Parallel.For(0, fullTotal, new ParallelOptions { MaxDegreeOfParallelism = degree, CancellationToken = ct }, j =>
            {
                int candidateIndex = needFull[j];
                try
                {
                    fullHashes[candidateIndex] = Hashing.FullHash(candidates[candidateIndex].Path, ct);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    fullHashes[candidateIndex] = null;
                }

                int done = Interlocked.Increment(ref fullDone);
                reporter.Report("ProgressStageComparingFileContents", 36 + 60.0 * done / fullTotal, "ProgressVerifyingFullContent", [done, fullTotal]);
            });
        }
        else
        {
            reporter.Report("ProgressStageComparingFileContents", 96, "ProgressPrefixComparisonFinished", force: true);
        }

        // Step 4: build the final groups keyed by size + content hash.
        var finals = new Dictionary<(long Size, string Hash), List<string>>();
        foreach (var group in quickGroups)
        {
            ct.ThrowIfCancellationRequested();
            long size = group.Key.Size;
            if (size <= Hashing.QuickHashBytes)
            {
                // The quick hash covered the whole file.
                finals[(size, "Q:" + group.Key.Hash)] = group.Value.Select(i => candidates[i].Path).ToList();
                continue;
            }

            var byFull = new Dictionary<string, List<string>>();
            foreach (int i in group.Value)
            {
                string? hash = fullHashes[i];
                if (hash is null) continue;
                if (!byFull.TryGetValue(hash, out var list))
                {
                    list = new List<string>(2);
                    byFull[hash] = list;
                }
                list.Add(candidates[i].Path);
            }

            foreach (var pair in byFull)
            {
                if (pair.Value.Count > 1) finals[(size, pair.Key)] = pair.Value;
            }
        }

        // Step 5: create FileItems and pick the copy to keep for each group.
        var groups = new List<GroupData>(finals.Count);
        reporter.Report("ProgressStageBuildingResults", 97, "ProgressPreparingDuplicateGroups", force: true);
        foreach (var files in finals.Values)
        {
            ct.ThrowIfCancellationRequested();
            var items = new List<FileItem>(files.Count);
            foreach (string path in files)
            {
                try
                {
                    var info = new FileInfo(path);
                    if (!info.Exists) continue;
                    items.Add(FileItem.FromFileInfo(info));
                }
                catch
                {
                    // Ignore files that disappeared during the scan.
                }
            }

            if (items.Count < 2) continue;
            var best = PickBest(items);
            best.IsBest = true;
            var data = new GroupData { Best = best };
            data.Files.AddRange(items);
            groups.Add(data);
        }

        reporter.Report("ProgressStageFinishingUp", 100, "ProgressDuplicateGroupsFound", [groups.Count], force: true);
        return groups;
    }

    private static List<GroupData> ScanByName(
        List<string> paths,
        ScanOptions options,
        CancellationToken ct,
        ProgressReporter reporter)
    {
        bool baseNameOnly = options.DuplicateMatchMode == DuplicateMatchMode.SameBaseName;
        string stageKey = baseNameOnly ? "ProgressStageComparingBaseNames" : "ProgressStageComparingFileNames";
        string detailKey = baseNameOnly ? "ProgressGroupingByBaseName" : "ProgressGroupingByFileName";
        reporter.Report(stageKey, 10, detailKey, [paths.Count], force: true);

        long minimumSize = Math.Max(1, options.MinimumDuplicateBytes);
        var byName = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        int index = 0;
        foreach (string path in paths)
        {
            if ((++index & 1023) == 0) ct.ThrowIfCancellationRequested();
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length < minimumSize) continue;
                string key = baseNameOnly ? Path.GetFileNameWithoutExtension(info.Name) : info.Name;
                if (string.IsNullOrEmpty(key)) continue;
                if (!byName.TryGetValue(key, out var list))
                {
                    list = new List<string>(2);
                    byName[key] = list;
                }
                list.Add(path);
            }
            catch
            {
                // The file may have been removed or locked; skip it.
            }
        }

        reporter.Report("ProgressStageBuildingResults", 90, "ProgressPreparingSimilarFileGroups", force: true);
        var groups = new List<GroupData>();
        foreach (var pair in byName)
        {
            ct.ThrowIfCancellationRequested();
            if (pair.Value.Count < 2) continue;

            var items = new List<FileItem>(pair.Value.Count);
            foreach (string path in pair.Value)
            {
                try
                {
                    var info = new FileInfo(path);
                    if (!info.Exists) continue;
                    items.Add(FileItem.FromFileInfo(info));
                }
                catch
                {
                    // Ignore files that disappeared during the scan.
                }
            }

            if (items.Count < 2) continue;
            var best = PickBest(items);
            best.IsBest = true;
            var data = new GroupData { Best = best };
            data.Files.AddRange(items);
            groups.Add(data);
        }

        reporter.Report("ProgressStageFinishingUp", 100, "ProgressSimilarFileGroupsFound", [groups.Count], force: true);
        return groups;
    }

    /// <summary>Keeps the oldest copy (by creation time), preferring shorter and alphabetically earlier paths.</summary>
    internal static FileItem PickBest(List<FileItem> items)
    {
        return items
            .OrderBy(f => f.Created)
            .ThenBy(f => f.Modified)
            .ThenBy(f => f.Path.Length)
            .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .First();
    }

    private readonly record struct Candidate(string Path, long Size);
}
