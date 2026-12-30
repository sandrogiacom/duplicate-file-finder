namespace DuplicateFileFinder.Services;

public interface IAppLog
{
    string CurrentFilePath { get; }

    void Info(string eventId, string operation, string? details = null);

    void Error(string eventId, string operation, Exception? exception = null, string? details = null);
}