using System.IO;
using System.Windows;
using System.Windows.Controls;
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

    private void OnBrowseFfmpegClick(object sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        var dialog = new OpenFolderDialog
        {
            Title = "Select the folder that contains ffmpeg.exe and ffprobe.exe",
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
