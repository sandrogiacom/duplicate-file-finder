using System.Globalization;

namespace DuplicateFileFinder.Models;

/// <summary>Formatting helpers shared by the UI and the view models.</summary>
public static class Format
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];

    /// <summary>Formats a byte count such as "1.04 MB" or "696.39 KB".</summary>
    public static string Bytes(long bytes, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        if (bytes < 0) bytes = 0;
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        if (unit == 0) return $"{bytes.ToString("N0", culture)} B";
        return $"{value.ToString("0.##", culture)} {Units[unit]}";
    }

    /// <summary>Formats a duration as hh:mm:ss (hours can exceed 24).</summary>
    public static string Duration(TimeSpan duration)
    {
        if (duration < TimeSpan.Zero) duration = TimeSpan.Zero;
        int totalHours = (int)duration.TotalHours;
        return $"{totalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}";
    }

    /// <summary>Short human readable date/time for lists.</summary>
    public static string DateTimeShort(DateTime value, CultureInfo? culture = null) =>
        value == default ? "-" : value.ToString("g", culture ?? CultureInfo.CurrentCulture);

    /// <summary>Compact count, e.g. 1,234.</summary>
    public static string Count(long value, CultureInfo? culture = null) => value.ToString("N0", culture ?? CultureInfo.CurrentCulture);
}
