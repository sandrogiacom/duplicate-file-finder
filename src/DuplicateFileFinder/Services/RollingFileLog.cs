using System.Globalization;
using System.IO;
using System.Text;

namespace DuplicateFileFinder.Services;

public sealed class RollingFileLog : IAppLog
{
    public const long DefaultMaximumFileBytes = 5_000_000;
    public const int DefaultMaximumFileCount = 10;

    private const int MaximumEntryBytes = 16_384;
    private const int MinimumFileBytes = 128;
    private static readonly UTF8Encoding Utf8WithoutBom = new(false);
    private readonly object _gate = new();
    private readonly string _directory;
    private readonly long _maximumFileBytes;
    private readonly int _maximumFileCount;

    public RollingFileLog(
        string directory,
        long maximumFileBytes = DefaultMaximumFileBytes,
        int maximumFileCount = DefaultMaximumFileCount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        if (maximumFileBytes < MinimumFileBytes) throw new ArgumentOutOfRangeException(nameof(maximumFileBytes));
        if (maximumFileCount < 1) throw new ArgumentOutOfRangeException(nameof(maximumFileCount));

        _directory = directory;
        _maximumFileBytes = maximumFileBytes;
        _maximumFileCount = maximumFileCount;
        CurrentFilePath = Path.Combine(directory, "app.log");
    }

    public string CurrentFilePath { get; }

    public void Info(string eventId, string operation, string? details = null) =>
        TryWrite("INFO", eventId, operation, details, null);

    public void Error(string eventId, string operation, Exception? exception = null, string? details = null) =>
        TryWrite("ERROR", eventId, operation, details, exception);

    private void TryWrite(string level, string eventId, string operation, string? details, Exception? exception)
    {
        byte[] line = CreateLine(level, eventId, operation, details, exception);
        if (line.LongLength > _maximumFileBytes) return;

        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                if (File.Exists(CurrentFilePath) && new FileInfo(CurrentFilePath).Length + line.LongLength > _maximumFileBytes)
                    RotateFiles();

                using var stream = new FileStream(CurrentFilePath, FileMode.Append, FileAccess.Write, FileShare.Read);
                if (stream.Length + line.LongLength > _maximumFileBytes) return;
                stream.Write(line);
            }
            catch
            {
                // Logging is best effort; a later event can retry after an I/O failure.
            }
        }
    }

    private byte[] CreateLine(string level, string eventId, string operation, string? details, Exception? exception)
    {
        string timestamp = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture);
        string prefix = $"{timestamp} {level} ";
        var payload = new StringBuilder()
            .Append("event=").Append(Sanitize(eventId))
            .Append(" operation=").Append(Sanitize(operation));

        if (!string.IsNullOrWhiteSpace(details)) payload.Append(" ").Append(Sanitize(details));
        if (exception is not null)
        {
            payload.Append(" exception=").Append(Sanitize(exception.GetType().Name))
                .Append(" hresult=0x").Append(exception.HResult.ToString("X8", CultureInfo.InvariantCulture));
        }

        int suffixBytes = Utf8WithoutBom.GetByteCount(Environment.NewLine);
        int payloadBudget = (int)Math.Min(MaximumEntryBytes, _maximumFileBytes - Utf8WithoutBom.GetByteCount(prefix) - suffixBytes);
        string boundedPayload = TruncateUtf8(payload.ToString(), payloadBudget);
        return Utf8WithoutBom.GetBytes(prefix + boundedPayload + Environment.NewLine);
    }

    private void RotateFiles()
    {
        if (_maximumFileCount > 1)
        {
            string oldestPath = GetHistoricalPath(_maximumFileCount - 1);
            if (File.Exists(oldestPath)) File.Delete(oldestPath);

            for (int index = _maximumFileCount - 2; index >= 1; index--)
            {
                string source = GetHistoricalPath(index);
                if (File.Exists(source)) File.Move(source, GetHistoricalPath(index + 1));
            }

            if (File.Exists(CurrentFilePath)) File.Move(CurrentFilePath, GetHistoricalPath(1));
        }
        else if (File.Exists(CurrentFilePath))
        {
            File.Delete(CurrentFilePath);
        }
    }

    private string GetHistoricalPath(int index) => Path.Combine(_directory, $"app.{index}.log");

    private static string Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "-";

        var result = new StringBuilder(Math.Min(value.Length, 4096));
        foreach (Rune rune in value.EnumerateRunes())
        {
            if (result.Length >= 4096) break;
            result.Append(Rune.IsControl(rune) ? " " : rune.ToString());
        }
        return result.ToString();
    }

    private static string TruncateUtf8(string value, int maximumBytes)
    {
        if (maximumBytes <= 0) return string.Empty;

        var result = new StringBuilder(Math.Min(value.Length, maximumBytes));
        int byteCount = 0;
        foreach (Rune rune in value.EnumerateRunes())
        {
            if (byteCount + rune.Utf8SequenceLength > maximumBytes) break;
            result.Append(rune.ToString());
            byteCount += rune.Utf8SequenceLength;
        }
        return result.ToString();
    }
}