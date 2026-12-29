using System.IO;
using DuplicateFileFinder.Models;

namespace DuplicateFileFinder.Services;

/// <summary>
/// Finds visually similar photos. Each decodable image gets a difference hash plus a small color
/// signature; a BK-tree quickly finds candidate pairs within the configured hash distance and a
/// color check rejects false positives (e.g. two solid but differently colored pictures).
/// </summary>
public sealed class PhotoScanService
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
        reporter.Report("Looking for photos", 0, "Scanning the selected folders...", indeterminate: true, force: true);

        var paths = FileEnumerator.EnumerateFiles(
            folders,
            options.IncludeHiddenFiles,
            ct,
            count => reporter.Report("Looking for photos", 0, $"{Format.Count(count)} files found...", indeterminate: true));

        var candidates = new List<FileItem>();
        int scanned = 0;
        foreach (string path in paths)
        {
            if ((++scanned & 255) == 0) ct.ThrowIfCancellationRequested();
            try
            {
                string extension = FileClassifier.NormalizeExtension(Path.GetExtension(path));
                if (FileClassifier.GetCategory(extension) != FileCategory.Images) continue;
                var info = new FileInfo(path);
                if (!info.Exists) continue;
                candidates.Add(FileItem.FromFileInfo(info));
            }
            catch
            {
                // Skip unreadable entries.
            }
        }

        int total = candidates.Count;
        if (total == 0)
        {
            reporter.Report("Finishing up", 100, "No photos were found in the selected folders", force: true);
            return [];
        }

        reporter.Report("Analyzing photos", 0, $"Creating visual signatures for {Format.Count(total)} photos...", force: true);

        // Decode fingerprints on a few dedicated STA threads (WPF imaging prefers STA).
        var fingerprints = new ImageFingerprint?[total];
        int nextIndex = -1;
        int done = 0;
        int unreadable = 0;
        int threadCount = Math.Clamp(Environment.ProcessorCount / 2 + 1, 2, 4);

        using (var pool = new StaWorkPool(threadCount, "PhotoScanner"))
        {
            var workers = new List<Task>(threadCount);
            for (int w = 0; w < threadCount; w++)
            {
                workers.Add(pool.RunAsync(() =>
                {
                    while (true)
                    {
                        ct.ThrowIfCancellationRequested();
                        int i = Interlocked.Increment(ref nextIndex);
                        if (i >= total) break;

                        try
                        {
                            fingerprints[i] = ImageDecoder.ComputeFingerprint(candidates[i].Path, ct);
                        }
                        catch (OperationCanceledException)
                        {
                            throw;
                        }
                        catch
                        {
                            fingerprints[i] = null;
                            Interlocked.Increment(ref unreadable);
                        }

                        int processed = Interlocked.Increment(ref done);
                        int bad = Volatile.Read(ref unreadable);
                        string detail = bad > 0
                            ? $"Analyzed {Format.Count(processed)} of {Format.Count(total)} photos ({Format.Count(bad)} could not be read)"
                            : $"Analyzed {Format.Count(processed)} of {Format.Count(total)} photos...";
                        reporter.Report("Analyzing photos", 96.0 * processed / total, detail);
                    }
                }));
            }

            try
            {
                Task.WaitAll(workers.ToArray(), ct);
            }
            catch (AggregateException ex) when (ex.InnerExceptions.All(e => e is OperationCanceledException))
            {
                throw new OperationCanceledException(ct);
            }
        }

        ct.ThrowIfCancellationRequested();
        bool exact = options.PhotoExactMatch;
        var clusters = new Dictionary<string, List<FileItem>>(StringComparer.Ordinal);

        if (exact)
        {
            // "Identical": compare the complete file content, like exact duplicate detection.
            reporter.Report("Comparing photos", 96, "Looking for identical photo files...", force: true);
            var hashes = new string?[total];
            int hashed = 0;
            int hashDegree = Math.Clamp(Environment.ProcessorCount, 2, 8);
            Parallel.For(0, total, new ParallelOptions { MaxDegreeOfParallelism = hashDegree, CancellationToken = ct }, i =>
            {
                try
                {
                    hashes[i] = Hashing.FullHash(candidates[i].Path, ct);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    hashes[i] = null;
                }

                int doneHashing = Interlocked.Increment(ref hashed);
                reporter.Report("Comparing photos", 96 + 3.5 * doneHashing / total, $"Checking file content: {Format.Count(doneHashing)} of {Format.Count(total)} photos...");
            });

            for (int i = 0; i < total; i++)
            {
                if (hashes[i] is not { } hash) continue;
                FileItem item = candidates[i];
                if (fingerprints[i] is { } fingerprint)
                {
                    item.Width = fingerprint.Width;
                    item.Height = fingerprint.Height;
                    item.ColorDepth = fingerprint.ColorDepth;
                    item.Signature = fingerprint.Signature;
                }

                string key = $"{item.Size}:{hash}";
                if (!clusters.TryGetValue(key, out var list))
                {
                    list = new List<FileItem>(2);
                    clusters[key] = list;
                }
                list.Add(item);
            }
        }
        else
        {
            reporter.Report("Comparing photos", 96, "Looking for visually similar photos...", force: false);

            // Build the similarity clusters.
            var unionFind = new UnionFind(total);
            var tree = new BkTree();
            var matches = new List<int>();
            int threshold = Math.Clamp(options.PhotoThreshold, 0, 32);
            int colorTolerance = Math.Clamp(options.PhotoColorTolerance, 0, 255);
            var valid = new List<int>(total);

            for (int i = 0; i < total; i++)
            {
                ct.ThrowIfCancellationRequested();
                ImageFingerprint? fingerprint = fingerprints[i];
                if (fingerprint is null) continue;

                FileItem item = candidates[i];
                item.Width = fingerprint.Width;
                item.Height = fingerprint.Height;
                item.ColorDepth = fingerprint.ColorDepth;
                item.Signature = fingerprint.Signature;
                valid.Add(i);

                matches.Clear();
                tree.Query(fingerprint.Signature.DHash, threshold, matches);
                foreach (int j in matches)
                {
                    ImageFingerprint? other = fingerprints[j];
                    if (other is null) continue;
                    if (colorTolerance > 0 && ImageMath.ColorDistance(fingerprint.Signature.Color, other.Signature.Color) > colorTolerance)
                        continue;
                    unionFind.Union(i, j);
                }
                tree.Add(fingerprint.Signature.DHash, i);
            }

            foreach (int i in valid)
            {
                int root = unionFind.Find(i);
                string key = root.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!clusters.TryGetValue(key, out var list))
                {
                    list = new List<FileItem>(2);
                    clusters[key] = list;
                }
                list.Add(candidates[i]);
            }
        }

        var groups = new List<GroupData>();
        foreach (var cluster in clusters.Values)
        {
            if (cluster.Count < 2) continue;
            FileItem best = PickBest(cluster);
            best.IsBest = true;
            var data = new GroupData { Best = best };
            data.Files.AddRange(cluster);
            groups.Add(data);
        }

        reporter.Report("Finishing up", 100, exact
            ? $"{Format.Count(groups.Count)} identical photo groups found"
            : $"{Format.Count(groups.Count)} similar photo groups found", force: true);
        return groups;
    }

    /// <summary>Keeps the highest quality copy: largest resolution, then highest bit depth, largest file and oldest copy.</summary>
    internal static FileItem PickBest(List<FileItem> items)
    {
        return items
            .OrderByDescending(f => (long)f.Width * f.Height)
            .ThenByDescending(f => f.ColorDepth)
            .ThenByDescending(f => f.Size)
            .ThenBy(f => f.Created)
            .ThenBy(f => f.Path.Length)
            .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .First();
    }
}
