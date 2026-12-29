using DuplicateFileFinder.Services;

namespace DuplicateFileFinder.Models;

/// <summary>
/// Named comparison levels and the thresholds they map to. The visual levels range from more
/// permissive to stricter matching; "Identical" compares the complete file content instead of perceptual hashes.
/// </summary>
public static class ComparisonPresets
{
    public const int SlightlyThreshold = 12;
    public const int SomewhatThreshold = 8;
    public const int VeryThreshold = 4;

    public const int SlightlyDurationTolerance = 5;
    public const int SomewhatDurationTolerance = 2;
    public const int VeryDurationTolerance = 1;

    public static int ThresholdFor(ComparisonLevel level) => level switch
    {
        ComparisonLevel.SlightlySimilar => SlightlyThreshold,
        ComparisonLevel.SomewhatSimilar => SomewhatThreshold,
        ComparisonLevel.VerySimilar => VeryThreshold,
        _ => 0
    };

    public static int DurationToleranceFor(ComparisonLevel level) => level switch
    {
        ComparisonLevel.SlightlySimilar => SlightlyDurationTolerance,
        ComparisonLevel.SomewhatSimilar => SomewhatDurationTolerance,
        ComparisonLevel.VerySimilar => VeryDurationTolerance,
        _ => 0
    };

    public static ComparisonLevel LevelForThreshold(int threshold) => threshold switch
    {
        SlightlyThreshold => ComparisonLevel.SlightlySimilar,
        SomewhatThreshold => ComparisonLevel.SomewhatSimilar,
        VeryThreshold => ComparisonLevel.VerySimilar,
        _ => ComparisonLevel.Custom
    };

    public static ComparisonLevel VideoLevelFor(int threshold, int durationToleranceSeconds) => (threshold, durationToleranceSeconds) switch
    {
        (SlightlyThreshold, SlightlyDurationTolerance) => ComparisonLevel.SlightlySimilar,
        (SomewhatThreshold, SomewhatDurationTolerance) => ComparisonLevel.SomewhatSimilar,
        (VeryThreshold, VeryDurationTolerance) => ComparisonLevel.VerySimilar,
        _ => ComparisonLevel.Custom
    };

    public static string DescribePhoto(ComparisonLevel level, int threshold, int colorTolerance) => level switch
    {
        ComparisonLevel.SlightlySimilar => $"Slightly similar: about 80% visual match (threshold {threshold}, color tolerance {colorTolerance}). Groups resized, re-saved, brightened or slightly edited photos.",
        ComparisonLevel.SomewhatSimilar => $"Somewhat similar: about 88% visual match (threshold {threshold}, color tolerance {colorTolerance}). Stricter: skips loosely related shots.",
        ComparisonLevel.VerySimilar => $"Very similar: about 94% visual match (threshold {threshold}, color tolerance {colorTolerance}). Only near-identical pictures are grouped.",
        ComparisonLevel.Identical => "Identical: only files with exactly the same content (byte-for-byte SHA-256) are grouped. Resized, re-saved or brightened copies are not included.",
        _ => $"Custom: visual threshold {threshold}, color tolerance {colorTolerance}. Fine-tune the sliders in Settings."
    };

    public static string DescribePhoto(ComparisonLevel level, int threshold, int colorTolerance, LocalizationService localization) => level switch
    {
        ComparisonLevel.SlightlySimilar => localization.Format("PhotoSummarySlightly", threshold, colorTolerance),
        ComparisonLevel.SomewhatSimilar => localization.Format("PhotoSummarySomewhat", threshold, colorTolerance),
        ComparisonLevel.VerySimilar => localization.Format("PhotoSummaryVery", threshold, colorTolerance),
        ComparisonLevel.Identical => localization["PhotoSummaryIdentical"],
        _ => localization.Format("PhotoSummaryCustom", threshold, colorTolerance)
    };

    public static string DescribeVideo(ComparisonLevel level, int threshold, int durationToleranceSeconds, int colorTolerance) => level switch
    {
        ComparisonLevel.SlightlySimilar => $"Slightly similar: frame threshold {threshold}, {ToleranceText(durationToleranceSeconds)}, color tolerance {colorTolerance}. Catches re-encodes, trims and edited versions.",
        ComparisonLevel.SomewhatSimilar => $"Somewhat similar: frame threshold {threshold}, {ToleranceText(durationToleranceSeconds)}, color tolerance {colorTolerance}. Balanced for everyday copies.",
        ComparisonLevel.VerySimilar => $"Very similar: frame threshold {threshold}, {ToleranceText(durationToleranceSeconds)}, color tolerance {colorTolerance}. Only near-identical footage is grouped.",
        ComparisonLevel.Identical => "Identical: only files with exactly the same content (byte-for-byte SHA-256) are grouped. Re-encoded, downscaled or trimmed copies are not included.",
        _ => $"Custom: frame threshold {threshold}, {ToleranceText(durationToleranceSeconds)}, color tolerance {colorTolerance}. Fine-tune the sliders in Settings."
    };

    public static string DescribeVideo(ComparisonLevel level, int threshold, int durationToleranceSeconds, int colorTolerance, LocalizationService localization)
    {
        string duration = durationToleranceSeconds <= 0
            ? localization["DurationSameLength"]
            : localization.Format("DurationWithin", durationToleranceSeconds);
        return level switch
        {
            ComparisonLevel.SlightlySimilar => localization.Format("VideoSummarySlightly", threshold, duration, colorTolerance),
            ComparisonLevel.SomewhatSimilar => localization.Format("VideoSummarySomewhat", threshold, duration, colorTolerance),
            ComparisonLevel.VerySimilar => localization.Format("VideoSummaryVery", threshold, duration, colorTolerance),
            ComparisonLevel.Identical => localization["VideoSummaryIdentical"],
            _ => localization.Format("VideoSummaryCustom", threshold, duration, colorTolerance)
        };
    }

    private static string ToleranceText(int seconds) => seconds <= 0
        ? "same length"
        : $"length within ±{seconds} s";

    public static string DescribeDuplicate(DuplicateMatchMode mode) => mode switch
    {
        DuplicateMatchMode.SameFileName => "Same file name: files with the same name (extension included) anywhere in the scanned folders are grouped, even when their content differs.",
        DuplicateMatchMode.SameBaseName => "Same name, any extension: files whose names match without the extension (for example report.docx, report.pdf and report.png) are grouped.",
        _ => "Same content: only byte-for-byte identical copies are grouped (SHA-256), whatever their names."
    };

    public static string DescribeDuplicate(DuplicateMatchMode mode, LocalizationService localization) => mode switch
    {
        DuplicateMatchMode.SameFileName => localization["DuplicateSummarySameFileName"],
        DuplicateMatchMode.SameBaseName => localization["DuplicateSummarySameBaseName"],
        _ => localization["DuplicateSummarySameContent"]
    };

    public static bool TryParseLevel(object? parameter, out ComparisonLevel level)
    {
        if (parameter is ComparisonLevel value && value != ComparisonLevel.Custom)
        {
            level = value;
            return true;
        }
        level = default;
        string? text = parameter?.ToString();
        return !string.IsNullOrWhiteSpace(text)
            && Enum.TryParse(text, ignoreCase: true, out level)
            && level != ComparisonLevel.Custom;
    }

    public static bool TryParseDuplicateMatchMode(object? parameter, out DuplicateMatchMode mode)
    {
        if (parameter is DuplicateMatchMode value)
        {
            mode = value;
            return true;
        }
        mode = default;
        string? text = parameter?.ToString();
        return !string.IsNullOrWhiteSpace(text) && Enum.TryParse(text, ignoreCase: true, out mode);
    }
}
