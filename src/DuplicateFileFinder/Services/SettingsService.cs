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

    public SettingsService()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        AppDataFolder = Path.Combine(appData, "DuplicateFileFinder");
        SettingsPath = Path.Combine(AppDataFolder, "settings.json");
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
            if (settings is null) return new AppSettings();
            settings.FfmpegFolder = settings.FfmpegFolder ?? string.Empty;
            return settings;
        }
        catch
        {
            // Corrupted or unreadable settings should never prevent the app from starting.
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
        catch
        {
            // Saving preferences is best effort.
        }
    }
}
