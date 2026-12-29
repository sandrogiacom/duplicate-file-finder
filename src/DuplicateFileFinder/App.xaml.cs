using System.Windows;
using DuplicateFileFinder.Services;

namespace DuplicateFileFinder;

public partial class App : Application
{
    public static LocalizationService Localization => (LocalizationService)Current.Resources["Localization"];
}
