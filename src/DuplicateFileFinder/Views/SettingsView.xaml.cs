using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DuplicateFileFinder.ViewModels;
using Microsoft.Win32;

namespace DuplicateFileFinder.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private void OnUiLanguageSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox combo || combo.SelectedValue is not string selectedLanguage || Vm is not { } vm) return;
        Dispatcher.BeginInvoke(DispatcherPriority.DataBind, new Action(() =>
        {
            if (!combo.IsLoaded || combo.SelectedValue is not string currentLanguage || currentLanguage != selectedLanguage) return;
            if (!string.Equals(currentLanguage, vm.EffectiveUiLanguage, StringComparison.Ordinal)) vm.SetUiLanguage(currentLanguage);
        }));
    }

    private void OnBrowseFfmpegClick(object sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        var dialog = new OpenFolderDialog
        {
            Title = App.Localization["SelectFfmpegFolderTitle"],
            InitialDirectory = Directory.Exists(vm.Settings.FfmpegFolder) ? vm.Settings.FfmpegFolder : string.Empty
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            vm.Settings.FfmpegFolder = dialog.FolderName;
        }
    }

    private void OnClearFfmpegClick(object sender, RoutedEventArgs e)
    {
        if (Vm is { } vm) vm.Settings.FfmpegFolder = string.Empty;
    }
}
