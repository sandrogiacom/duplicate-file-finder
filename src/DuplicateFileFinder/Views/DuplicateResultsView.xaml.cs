using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DuplicateFileFinder.Models;
using DuplicateFileFinder.ViewModels;

namespace DuplicateFileFinder.Views;

public partial class DuplicateResultsView : UserControl
{
    public DuplicateResultsView()
    {
        InitializeComponent();
    }

    private ModeSessionViewModel? Session => DataContext as ModeSessionViewModel;

    private static FileItem? ItemOf(object sender) => (sender as FrameworkElement)?.DataContext as FileItem;

    private void OnRowMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2) return;
        if (sender is FrameworkElement { DataContext: FileItem file } && Session is { } session)
        {
            session.OpenFile(file);
            e.Handled = true;
        }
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

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement source) return;
        Border? row = FindAncestorRow(source);
        if (row?.ContextMenu is not { } menu) return;

        menu.PlacementTarget = source;
        menu.Placement = PlacementMode.Bottom;
        menu.DataContext = source.DataContext;
        menu.IsOpen = true;
    }

    private static Border? FindAncestorRow(DependencyObject start)
    {
        DependencyObject? current = VisualTreeHelper.GetParent(start);
        while (current is not null)
        {
            if (current is Border { ContextMenu: not null } border) return border;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }
}
