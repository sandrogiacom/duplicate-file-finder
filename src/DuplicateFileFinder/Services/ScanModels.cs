using DuplicateFileFinder.Models;

namespace DuplicateFileFinder.Services;

/// <summary>A folder and whether its sub-folders should be scanned.</summary>
public readonly record struct FolderSpec(string Path, bool IncludeSubfolders);

/// <summary>Progress information reported by the scan services.</summary>
/// <param name="Stage">Short stage description, e.g. "Comparing file contents".</param>
/// <param name="Percent">Progress between 0 and 100 (ignored when <paramref name="IsIndeterminate"/> is true).</param>
/// <param name="Detail">Secondary detail line.</param>
/// <param name="IsIndeterminate">True while the total amount of work is still unknown.</param>
public sealed record ScanProgress(string Stage, double Percent, string Detail, bool IsIndeterminate = false);

/// <summary>A group of identical or similar files plus the copy recommended to keep.</summary>
public sealed class GroupData
{
    public List<FileItem> Files { get; } = new();
    public FileItem Best { get; set; } = null!;
}

/// <summary>Throttles progress callbacks so the UI thread is not flooded.</summary>
internal sealed class ProgressReporter
{
    private readonly IProgress<ScanProgress>? _progress;
    private readonly object _gate = new();
    private long _lastTicks = -1000;
    private int _lastPercent = -1;

    public ProgressReporter(IProgress<ScanProgress>? progress) => _progress = progress;

    public void Report(string stage, double percent, string detail, bool indeterminate = false, bool force = false)
    {
        if (_progress is null) return;
        lock (_gate)
        {
            long now = Environment.TickCount64;
            int rounded = (int)Math.Round(percent);
            bool changed = rounded != _lastPercent;
            if (!force && now - _lastTicks < 40 && !(changed && percent >= 100)) return;
            _lastTicks = now;
            _lastPercent = rounded;
        }
        _progress.Report(new ScanProgress(stage, Math.Clamp(percent, 0, 100), detail, indeterminate));
    }
}
