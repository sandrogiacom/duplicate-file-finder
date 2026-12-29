using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace DuplicateFileFinder.Services;

public sealed record FfmpegPaths(string Ffmpeg, string Ffprobe);

public sealed record VideoInfo(int Width, int Height, TimeSpan Duration, double FrameRate, string? Codec);

public sealed class FrameSignature
{
    public ulong Hash { get; init; }
    public byte[] Color { get; init; } = [];
}

public sealed class VideoSignature
{
    public List<FrameSignature> Frames { get; init; } = [];
}

/// <summary>Signature used by the "Identical" level: the SHA-256 of the whole file.</summary>
public sealed class ExactContentSignature
{
    public string Hash { get; init; } = string.Empty;
}

/// <summary>Thrown when FFmpeg/FFprobe cannot be found; the UI turns this into a helpful message.</summary>
public sealed class VideoToolsMissingException : Exception
{
    public VideoToolsMissingException()
        : base("FFmpeg was not found. Similar Videos needs ffmpeg.exe and ffprobe.exe. " +
               "Install FFmpeg (for example with \"winget install Gyan.FFmpeg\") or set the FFmpeg folder in Settings.")
    {
    }
}

public static class FfmpegLocator
{
    /// <summary>Finds ffmpeg.exe and ffprobe.exe in the configured folder or on PATH.</summary>
    public static FfmpegPaths? Locate(string? configuredFolder)
    {
        var directories = new List<string>();
        if (!string.IsNullOrWhiteSpace(configuredFolder))
        {
            string configured = configuredFolder.Trim().Trim('"');
            if (Directory.Exists(configured)) directories.Add(configured);
            else if (File.Exists(configured)) directories.Add(Path.GetDirectoryName(configured) ?? string.Empty);
        }

        string? pathVariable = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(pathVariable))
        {
            directories.AddRange(pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        directories.Add(Path.Combine(localAppData, "Microsoft", "WinGet", "Links"));

        foreach (string directory in directories)
        {
            try
            {
                if (directory.Length == 0) continue;
                string ffmpeg = Path.Combine(directory, "ffmpeg.exe");
                string ffprobe = Path.Combine(directory, "ffprobe.exe");
                if (File.Exists(ffmpeg) && File.Exists(ffprobe)) return new FfmpegPaths(ffmpeg, ffprobe);
            }
            catch
            {
                // Ignore malformed PATH entries.
            }
        }
        return null;
    }
}

public static class VideoSignatureComparer
{
    /// <summary>
    /// Compares two video signatures. Frames are matched in both directions (each frame finds its
    /// closest frame in the other video); the score is the larger of the two average distances.
    /// A frame pair only counts when its average color is within the configured tolerance.
    /// When durations are given, their lengths must also be within <paramref name="maxDurationSeconds"/>.
    /// </summary>
    public static bool AreSimilar(
        VideoSignature a,
        VideoSignature b,
        int maxDistance,
        int colorTolerance,
        TimeSpan durationA = default,
        TimeSpan durationB = default,
        double maxDurationSeconds = double.PositiveInfinity)
    {
        if (a.Frames.Count == 0 || b.Frames.Count == 0) return false;
        if (!DurationsMatch(durationA, durationB, maxDurationSeconds)) return false;
        double forward = AverageNearestDistance(a, b, colorTolerance);
        if (double.IsNaN(forward)) return false;
        double backward = AverageNearestDistance(b, a, colorTolerance);
        if (double.IsNaN(backward)) return false;
        return Math.Max(forward, backward) <= maxDistance;
    }

    /// <summary>
    /// True when two video lengths differ by at most <paramref name="maxDurationSeconds"/> (a small
    /// tolerance absorbs container rounding). Unknown lengths (zero) never reject a match.
    /// </summary>
    public static bool DurationsMatch(TimeSpan a, TimeSpan b, double maxDurationSeconds)
    {
        if (double.IsPositiveInfinity(maxDurationSeconds)) return true;
        if (a <= TimeSpan.Zero || b <= TimeSpan.Zero) return true;
        return Math.Abs(a.TotalSeconds - b.TotalSeconds) <= Math.Max(0, maxDurationSeconds) + 0.05;
    }

    private static double AverageNearestDistance(VideoSignature from, VideoSignature to, int colorTolerance)
    {
        double sum = 0;
        foreach (FrameSignature source in from.Frames)
        {
            int best = int.MaxValue;
            foreach (FrameSignature target in to.Frames)
            {
                if (colorTolerance > 0 && ImageMath.ColorDistance(source.Color, target.Color) > colorTolerance) continue;
                int distance = ImageMath.Hamming(source.Hash, target.Hash);
                if (distance < best) best = distance;
            }
            if (best == int.MaxValue) return double.NaN;
            sum += best;
        }
        return sum / from.Frames.Count;
    }
}

/// <summary>Thin async wrappers around the ffmpeg/ffprobe command line tools.</summary>
public static class VideoTools
{
    /// <summary>Frame size (square) used when extracting hashing frames from videos.</summary>
    public const int FrameSize = 32;

    public static async Task<VideoInfo?> ProbeAsync(string ffprobe, string file, CancellationToken ct)
    {
        string[] args =
        [
            "-v", "error", "-print_format", "json", "-show_entries",
            "stream=width,height,avg_frame_rate,r_frame_rate,codec_name:format=duration",
            "-select_streams", "v:0", file
        ];
        var result = await RunTextAsync(ffprobe, args, ct).ConfigureAwait(false);
        if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.StdOut)) return null;

        try
        {
            using var document = JsonDocument.Parse(result.StdOut);
            var root = document.RootElement;
            int width = 0, height = 0;
            double frameRate = 0;
            string? codec = null;

            if (root.TryGetProperty("streams", out var streams) && streams.ValueKind == JsonValueKind.Array && streams.GetArrayLength() > 0)
            {
                var stream = streams[0];
                width = GetInt(stream, "width");
                height = GetInt(stream, "height");
                codec = stream.TryGetProperty("codec_name", out var codecElement) ? codecElement.GetString() : null;
                frameRate = ParseFraction(GetString(stream, "avg_frame_rate"));
                if (frameRate <= 0) frameRate = ParseFraction(GetString(stream, "r_frame_rate"));
            }

            double seconds = 0;
            if (root.TryGetProperty("format", out var format) && format.TryGetProperty("duration", out var durationElement))
            {
                double.TryParse(durationElement.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out seconds);
            }

            if (width <= 0 || height <= 0) return null;
            return new VideoInfo(width, height, seconds > 0 ? TimeSpan.FromSeconds(seconds) : TimeSpan.Zero, frameRate, codec);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Extracts one 32x32 RGB24 frame at the given timestamp; null when no frame could be read.</summary>
    public static async Task<byte[]?> GetFrameRgbAsync(string ffmpeg, string file, double seconds, CancellationToken ct)
    {
        string time = Math.Max(0, seconds).ToString("0.###", CultureInfo.InvariantCulture);
        string[] args =
        [
            "-v", "error", "-nostdin", "-ss", time, "-i", file,
            "-frames:v", "1", "-an", "-sn",
            "-vf", $"scale={FrameSize}:{FrameSize}:flags=bilinear",
            "-f", "rawvideo", "-pix_fmt", "rgb24", "pipe:1"
        ];
        byte[]? data = await RunBinaryAsync(ffmpeg, args, ct).ConfigureAwait(false);
        int expected = FrameSize * FrameSize * 3;
        if (data is null || data.Length < expected) return null;
        return data.Length == expected ? data : data.AsSpan(0, expected).ToArray();
    }

    /// <summary>Extracts a PNG frame scaled to the requested width; null when no frame could be read.</summary>
    public static async Task<byte[]?> GetThumbnailPngAsync(string ffmpeg, string file, double seconds, int width, CancellationToken ct)
    {
        string time = Math.Max(0, seconds).ToString("0.###", CultureInfo.InvariantCulture);
        string[] args =
        [
            "-v", "error", "-nostdin", "-ss", time, "-i", file,
            "-frames:v", "1", "-an", "-sn",
            "-vf", $"scale={width}:-2:flags=bilinear",
            "-f", "image2pipe", "-vcodec", "png", "pipe:1"
        ];
        byte[]? data = await RunBinaryAsync(ffmpeg, args, ct).ConfigureAwait(false);
        return data is { Length: > 0 } ? data : null;
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunTextAsync(string exe, string[] args, CancellationToken ct)
    {
        using var process = new Process { StartInfo = CreateStartInfo(exe, args, redirectOutput: true) };
        process.Start();
        var outTask = process.StandardOutput.ReadToEndAsync(ct);
        var errTask = process.StandardError.ReadToEndAsync(ct);
        try
        {
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }
        return (process.ExitCode, await outTask.ConfigureAwait(false), await errTask.ConfigureAwait(false));
    }

    private static async Task<byte[]?> RunBinaryAsync(string exe, string[] args, CancellationToken ct)
    {
        using var process = new Process { StartInfo = CreateStartInfo(exe, args, redirectOutput: true) };
        try
        {
            process.Start();
            using var buffer = new MemoryStream();
            var copyTask = process.StandardOutput.BaseStream.CopyToAsync(buffer, ct);
            var errTask = process.StandardError.ReadToEndAsync(ct);
            try
            {
                await process.WaitForExitAsync(ct).ConfigureAwait(false);
                await copyTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                TryKill(process);
                throw;
            }
            await errTask.ConfigureAwait(false);
            return process.ExitCode == 0 ? buffer.ToArray() : null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    private static ProcessStartInfo CreateStartInfo(string exe, string[] args, bool redirectOutput)
    {
        var info = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = redirectOutput,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string arg in args) info.ArgumentList.Add(arg);
        return info;
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch
        {
            // ignored
        }
    }

    private static int GetInt(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt32(out int result) ? result : 0;

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static double ParseFraction(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return 0;
        int slash = value.IndexOf('/');
        if (slash < 0)
        {
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double single) ? single : 0;
        }

        if (double.TryParse(value.AsSpan(0, slash), NumberStyles.Float, CultureInfo.InvariantCulture, out double numerator) &&
            double.TryParse(value.AsSpan(slash + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double denominator) &&
            denominator > 0)
        {
            return numerator / denominator;
        }
        return 0;
    }
}
