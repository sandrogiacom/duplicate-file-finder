using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DuplicateFileFinder.Controls;

/// <summary>A tiny vector icon control. The glyph is taken from <see cref="Geometry"/> and painted with the inherited Foreground.</summary>
public sealed class Icon : Control
{
    public static readonly DependencyProperty GeometryProperty = DependencyProperty.Register(
        nameof(Geometry), typeof(Geometry), typeof(Icon), new PropertyMetadata(null));

    public Geometry? Geometry
    {
        get => (Geometry?)GetValue(GeometryProperty);
        set => SetValue(GeometryProperty, value);
    }
}

/// <summary>Looks up vector geometries from the application resources by key.</summary>
public static class IconResources
{
    public static Geometry? Get(string key)
    {
        return Application.Current?.TryFindResource(key) as Geometry;
    }
}
