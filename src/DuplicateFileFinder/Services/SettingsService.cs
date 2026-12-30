using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DuplicateFileFinder.Models;

namespace DuplicateFileFinder.Services;

/// <summary>Loads and saves <see cref="AppSettings"/> as JSON in %LocalAppData%.</summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IAppLog _appLog;

    public SettingsService(IAppLog appLog) : this(appLog, ResolveAppDataFolder())
    {
    }

    internal SettingsService(IAppLog appLog, string appDataFolder)
    {
        _appLog = appLog ?? throw new ArgumentNullException(nameof(appLog));
        ArgumentException.ThrowIfNullOrWhiteSpace(appDataFolder);
        AppDataFolder = appDataFolder;
        SettingsPath = Path.Combine(AppDataFolder, "settings.json");
    }

    public static string ResolveAppDataFolder()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(appData, "DuplicateFileFinder");
    }

    public string AppDataFolder { get; }
    public string SettingsPath { get; }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new AppSettings();
            string json = File.ReadAllText(SettingsPath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
            if (settings is null)
            {
                _appLog.Error("settings.load.invalid", "settings.load", details: "reason=null_document");
                return new AppSettings();
            }
            settings.FfmpegFolder = settings.FfmpegFolder ?? string.Empty;
            return settings;
        }
        catch (Exception ex)
        {
            // Corrupted or unreadable settings should never prevent the app from starting.
            _appLog.Error("settings.load.failed", "settings.load", ex);
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(AppDataFolder);
            string json = JsonSerializer.Serialize(settings, SerializerOptions);
            File.WriteAllText(SettingsPath, json);
        }
        catch (Exception ex)
        {
            // Saving preferences is best effort.
            _appLog.Error("settings.save.failed", "settings.save", ex);
        }
    }
}
