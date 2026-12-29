using System.Collections.Concurrent;
using System.IO;
using DuplicateFileFinder.Models;

namespace DuplicateFileFinder.Services;

/// <summary>
/// Finds visually similar videos. Three frames (at 20%, 50% and 80% of the duration) are extracted
/// with FFmpeg, hashed and compared; re-encodes, resizes and trims of the same footage group together.
/// </summary>
public sealed class VideoScanService
{
    private static readonly double[] FrameFractions = [0.2, 0.5, 0.8];

    public async Task<List<GroupData>> ScanAsync(
        IReadOnlyList<FolderSpec> folders,
        ScanOptions options,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var reporter = new ProgressReporter(progress);

        reporter.Report("Checking video tools", 0, "Looking for FFmpeg...", indeterminate: true, force: true);
        FfmpegPaths tools = FfmpegLocator.Locate(options.FfmpegFolder) ?? throw new VideoToolsMissingException();

        reporter.Report("Looking for videos", 0, "Scanning the selected folders...", indeterminate: true, force: true);
        var paths = await Task.Run(
            () => FileEnumerator.EnumerateFiles(
                folders,
                options.IncludeHiddenFiles,
                cancellationToken,
                count => reporter.Report("Looking for videos", 0, $"{Format.Count(count)} files found...", indeterminate: true)),
            cancellationToken).ConfigureAwait(false);

        var candidates = new List<FileItem>();
        int scanned = 0;
        foreach (string path in paths)
        {
            if ((++scanned & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
            try
            {
                string extension = FileClassifier.NormalizeExtension(Path.GetExtension(path));
                if (FileClassifier.GetCategory(extension) != FileCategory.Videos) continue;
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
            reporter.Report("Finishing up", 100, "No videos were found in the selected folders", force: true);
            return [];
        }

        reporter.Report("Analyzing videos", 0, $"Extracting key frames from {Format.Count(total)} videos...", force: true);

        var entries = new ConcurrentBag<FileItem>();
        int done = 0;
        int skipped = 0;
        int parallelism = Math.Clamp(Environment.ProcessorCount / 3 + 1, 1, 3);
        bool exact = options.VideoExactMatch;

        await Parallel.ForEachAsync(
            Enumerable.Range(0, total),
            new ParallelOptions { MaxDegreeOfParallelism = parallelism, CancellationToken = cancellationToken },
            async (index, token) =>
            {
                FileItem item = candidates[index];
                try
                {
                    VideoInfo? info = await VideoTools.ProbeAsync(tools.Ffprobe, item.Path, token).ConfigureAwait(false);
                    if (info is not null)
                    {
                        item.Width = info.Width;
                        item.Height = info.Height;
                        item.Duration = info.Duration;
                        item.FrameRate = info.FrameRate;
                        item.Codec = info.Codec;

                        if (exact)
                        {
                            // "Identical": compare the complete file content instead of frame hashes.
                            string? hash = null;
                            try
                            {
                                hash = Hashing.FullHash(item.Path, token);
                            }
                            catch (OperationCanceledException)
                            {
                                throw;
                            }
                            catch
                            {
                                hash = null;
                            }

                            if (hash is not null)
                            {
                                item.Signature = new ExactContentSignature { Hash = hash };
                                entries.Add(item);
                            }
                            else
                            {
                                Interlocked.Increment(ref skipped);
                            }
                        }
                        else
                        {
                            var frames = new List<FrameSignature>(FrameFractions.Length);
                            foreach (double fraction in FrameFractions)
                            {
                                token.ThrowIfCancellationRequested();
                                double seconds = info.Duration.TotalSeconds > 0 ? info.Duration.TotalSeconds * fraction : 0;
                                byte[]? rgb = await VideoTools.GetFrameRgbAsync(tools.Ffmpeg, item.Path, seconds, token).ConfigureAwait(false);
                                if (rgb is null && seconds > 0.05)
                                {
                                    // Some very short or odd files fail at a seek offset; frame 0 is a good fallback.
                                    rgb = await VideoTools.GetFrameRgbAsync(tools.Ffmpeg, item.Path, 0, token).ConfigureAwait(false);
                                }
                                if (rgb is null) continue;

                                ImageSignature signature = ImageMath.ComputeSignature(rgb, VideoTools.FrameSize, VideoTools.FrameSize, 3, bgra: false);
                                frames.Add(new FrameSignature { Hash = signature.DHash, Color = signature.Color });
                            }

                            if (frames.Count > 0)
                            {
                                item.Signature = new VideoSignature { Frames = frames };
                                entries.Add(item);
                            }
                            else
                            {
                                Interlocked.Increment(ref skipped);
                            }
                        }
                    }
                    else
                    {
                        Interlocked.Increment(ref skipped);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    Interlocked.Increment(ref skipped);
                }

                int processed = Interlocked.Increment(ref done);
                int bad = Volatile.Read(ref skipped);
                string detail = bad > 0
                    ? $"Analyzed {Format.Count(processed)} of {Format.Count(total)} videos ({Format.Count(bad)} could not be read)"
                    : $"Analyzed {Format.Count(processed)} of {Format.Count(total)} videos...";
                reporter.Report("Analyzing videos", 97.0 * processed / total, detail);
            }).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        var list = entries.ToList();
        list.Sort((a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
        var groups = new List<GroupData>();

        if (exact)
        {
            reporter.Report("Comparing videos", 97.5, "Looking for identical video files...", force: true);
            var byContent = new Dictionary<(long Size, string Hash), List<FileItem>>();
            foreach (FileItem item in list)
            {
                if (item.Signature is not ExactContentSignature signature) continue;
                var key = (item.Size, signature.Hash);
                if (!byContent.TryGetValue(key, out var contentCluster))
                {
                    contentCluster = new List<FileItem>(2);
                    byContent[key] = contentCluster;
                }
                contentCluster.Add(item);
            }

            foreach (var cluster in byContent.Values)
            {
                if (cluster.Count < 2) continue;
                FileItem best = PickBest(cluster);
                best.IsBest = true;
                var data = new GroupData { Best = best };
                data.Files.AddRange(cluster);
                groups.Add(data);
            }

            reporter.Report("Finishing up", 100, $"{Format.Count(groups.Count)} identical video groups found", force: true);
            return groups;
        }

        reporter.Report("Comparing videos", 97.5, "Looking for visually similar videos...", force: true);

        int threshold = Math.Clamp(options.VideoThreshold, 0, 32);
        int colorTolerance = Math.Clamp(options.VideoColorTolerance, 0, 255);
        double durationTolerance = Math.Max(0, options.VideoDurationToleranceSeconds);
        var unionFind = new UnionFind(list.Count);
        for (int i = 0; i < list.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var first = (VideoSignature)list[i].Signature!;
            for (int j = i + 1; j < list.Count; j++)
            {
                var second = (VideoSignature)list[j].Signature!;
                if (VideoSignatureComparer.AreSimilar(first, second, threshold, colorTolerance, list[i].Duration, list[j].Duration, durationTolerance))
                    unionFind.Union(i, j);
            }
        }

        var clusters = new Dictionary<int, List<FileItem>>();
        for (int i = 0; i < list.Count; i++)
        {
            int root = unionFind.Find(i);
            if (!clusters.TryGetValue(root, out var cluster))
            {
                cluster = new List<FileItem>(2);
                clusters[root] = cluster;
            }
            cluster.Add(list[i]);
        }

        foreach (var cluster in clusters.Values)
        {
            if (cluster.Count < 2) continue;
            FileItem best = PickBest(cluster);
            best.IsBest = true;
            var data = new GroupData { Best = best };
            data.Files.AddRange(cluster);
            groups.Add(data);
        }

        reporter.Report("Finishing up", 100, $"{Format.Count(groups.Count)} similar video groups found", force: true);
        return groups;
    }

    /// <summary>Keeps the highest quality copy: largest resolution, then largest file, longest duration and oldest copy.</summary>
    internal static FileItem PickBest(List<FileItem> items)
    {
        return items
            .OrderByDescending(f => (long)f.Width * f.Height)
            .ThenByDescending(f => f.Size)
            .ThenByDescending(f => f.Duration)
            .ThenBy(f => f.Created)
            .ThenBy(f => f.Path.Length)
            .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .First();
    }
}
