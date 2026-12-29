using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DuplicateFileFinder.Models;

namespace DuplicateFileFinder.Controls;

/// <summary>A colored rounded tile with a file type glyph. Scales cleanly from 16 px to 96 px.</summary>
public partial class FileTypeIcon : UserControl
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(FileIconKind), typeof(FileTypeIcon),
        new PropertyMetadata(FileIconKind.Generic, OnKindChanged));

    public FileTypeIcon()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateProportions();
        UpdateVisual();
        UpdateProportions();
    }

    public FileIconKind Kind
    {
        get => (FileIconKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    private static void OnKindChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((FileTypeIcon)d).UpdateVisual();

    private void UpdateProportions()
    {
        double size = ActualWidth > 0 ? ActualWidth : 32;
        if (double.IsNaN(size) || size <= 0) size = 32;
        Tile.CornerRadius = new CornerRadius(Math.Max(3, size * 0.24));
        Glyph.Width = Math.Max(8, size * 0.56);
        Glyph.Height = Math.Max(8, size * 0.56);
    }

    private void UpdateVisual()
    {
        (string color, string iconKey) = Kind switch
        {
            FileIconKind.Text => ("#4F7FB8", "IcoFileEarmarkTextFill"),
            FileIconKind.Image => ("#1E9E6A", "IcoFileEarmarkImageFill"),
            FileIconKind.Video => ("#7558DC", "IcoFileEarmarkPlayFill"),
            FileIconKind.Audio => ("#D9821E", "IcoFileEarmarkMusicFill"),
            FileIconKind.Archive => ("#B48528", "IcoFileEarmarkZipFill"),
            FileIconKind.Code => ("#2F86D8", "IcoFileEarmarkCodeFill"),
            FileIconKind.Pdf => ("#DE3B40", "IcoFileEarmarkPdfFill"),
            FileIconKind.Word => ("#2B6FD6", "IcoFileEarmarkWordFill"),
            FileIconKind.Excel => ("#1B8C5A", "IcoFileEarmarkExcelFill"),
            FileIconKind.PowerPoint => ("#D0522E", "IcoFileEarmarkPptFill"),
            FileIconKind.Font => ("#7C5CC4", "IcoFileEarmarkFontFill"),
            FileIconKind.Executable => ("#5C6E85", "IcoFileEarmarkArrowDownFill"),
            FileIconKind.Generic => ("#7A8BA0", "IcoFileEarmarkFill"),
            _ => ("#7A8BA0", "IcoFileEarmarkFill")
        };

        Tile.Background = CreateBrush(color);
        Geometry? geometry = IconResources.Get(iconKey) ?? IconResources.Get("IcoFileEarmarkFill");
        Glyph.Data = geometry;
    }

    private static SolidColorBrush CreateBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
