using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DuplicateFileFinder.Models;
using DuplicateFileFinder.ViewModels;

namespace DuplicateFileFinder.Views;

public partial class SimilarResultsView : UserControl
{
    public SimilarResultsView()
    {
        InitializeComponent();
    }

    private ModeSessionViewModel? Session => DataContext as ModeSessionViewModel;

    private static FileItem? ItemOf(object sender) => (sender as FrameworkElement)?.DataContext as FileItem;

    private void OnTileMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FileItem file } || Session is not { } session) return;

        // Ignore clicks on the checkbox itself so the user can toggle it without changing the preview.
        if (e.OriginalSource is DependencyObject source && FindAncestor<CheckBox>(source) is not null) return;

        session.SelectFile(file);
        if (e.ClickCount == 2)
        {
            session.OpenFile(file);
            e.Handled = true;
        }
    }

    private void OnOpenSelectedClick(object sender, RoutedEventArgs e)
    {
        if (Session is { SelectedFile: { } file } session) session.OpenFile(file);
    }

    private void OnOpenSelectedLocationClick(object sender, RoutedEventArgs e)
    {
        if (Session is { SelectedFile: { } file } session) session.OpenFileLocation(file);
    }

    private void OnOpenFileClick(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is { } file) Session?.OpenFile(file);
    }

    private void OnOpenFileLocationClick(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is { } file) Session?.OpenFileLocation(file);
    }

    private void OnRecycleClick(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is { } file && Session is { } session) _ = session.MoveFileToRecycleBinAsync(file);
    }

    private void OnDeletePermanentlyClick(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is { } file && Session is { } session) _ = session.DeleteFilePermanentlyAsync(file);
    }

    private static T? FindAncestor<T>(DependencyObject start) where T : DependencyObject
    {
        DependencyObject? current = start;
        while (current is not null)
        {
            if (current is T match) return match;
            current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
        }
        return null;
    }
}
