using System.IO;
using System.Windows;
using System.Windows.Controls;
using DuplicateFileFinder.ViewModels;
using Microsoft.Win32;

namespace DuplicateFileFinder.Views;

public partial class FolderPickerView : UserControl
{
    public FolderPickerView()
    {
        InitializeComponent();
    }

    private ModeSessionViewModel? Session => DataContext as ModeSessionViewModel;

    private void OnAddFolderClick(object sender, RoutedEventArgs e)
    {
        if (Session is not { } session) return;

        var dialog = new OpenFolderDialog
        {
            Title = App.Localization["SelectFolderToScan"],
            Multiselect = true
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            session.AddFolders(dialog.FolderNames);
        }
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        bool hasFolders = e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = hasFolders ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (Session is not { } session) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;

        var folders = new List<string>();
        foreach (string path in paths)
        {
            if (Directory.Exists(path))
            {
                folders.Add(path);
            }
            else if (File.Exists(path) && !string.IsNullOrEmpty(Path.GetDirectoryName(path)))
            {
                // Dropping files adds the folders that contain them.
                folders.Add(Path.GetDirectoryName(path)!);
            }
        }

        if (folders.Count > 0) session.AddFolders(folders);
        e.Handled = true;
    }
}
