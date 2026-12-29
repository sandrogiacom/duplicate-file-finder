using System.Collections;
using System.Linq;
using System.Globalization;
using System.Resources;
using DuplicateFileFinder.ViewModels;

namespace DuplicateFileFinder.Services;

/// <summary>Provides the shared, explicitly cultured application string catalog.</summary>
public sealed class LocalizationService : ObservableObject
{
    private static readonly ResourceManager Resources = new("DuplicateFileFinder.Resources.Strings", typeof(LocalizationService).Assembly);
    private CultureInfo _culture = CultureInfo.GetCultureInfo("en-US");

    public CultureInfo Culture => _culture;
    public string LanguageCode => _culture.Name;

    public string this[string key] => Resources.GetString(key, _culture) ?? key;

    public string Format(string key, params object?[] arguments) => arguments.Length == 0
        ? this[key]
        : string.Format(_culture, this[key], arguments);

    public IReadOnlyCollection<string> GetKeys()
    {
        CultureInfo resourceCulture = _culture.Name == "en-US" ? CultureInfo.InvariantCulture : _culture;
        return Resources.GetResourceSet(resourceCulture, createIfNotExists: true, tryParents: false)!
        .Cast<DictionaryEntry>()
        .Select(entry => (string)entry.Key)
        .Order(StringComparer.Ordinal)
        .ToArray();
    }

    public void SetLanguage(string languageCode)
    {
        CultureInfo culture = languageCode switch
        {
            "pt-BR" => CultureInfo.GetCultureInfo("pt-BR"),
            "en-US" => CultureInfo.GetCultureInfo("en-US"),
            _ => throw new ArgumentOutOfRangeException(nameof(languageCode), languageCode, "Unsupported UI language.")
        };

        if (_culture.Equals(culture)) return;
        _culture = culture;
        OnPropertyChanged(nameof(Culture));
        OnPropertyChanged(nameof(LanguageCode));
        OnPropertyChanged("Item[]");
    }

    public static string ResolveLanguage(string? preference, string? windowsDisplayLanguage)
    {
        string? normalizedPreference = NormalizeLanguage(preference);
        if (normalizedPreference is not null) return normalizedPreference;

        return windowsDisplayLanguage?.StartsWith("pt", StringComparison.OrdinalIgnoreCase) == true
            ? "pt-BR"
            : "en-US";
    }

    private static string? NormalizeLanguage(string? languageCode) => languageCode?.Trim().ToLowerInvariant() switch
    {
        "pt-br" => "pt-BR",
        "en-us" => "en-US",
        _ => null
    };
}