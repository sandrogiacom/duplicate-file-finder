using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace DuplicateFileFinder.Converters;

/// <summary>Converts an enum (or any value) to bool for radio-style bindings using ConverterParameter.</summary>
public sealed class EnumMatchConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null || parameter is null) return false;
        return string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not true || parameter is null || targetType is null) return Binding.DoNothing;
        try
        {
            return Enum.Parse(targetType, parameter.ToString()!, ignoreCase: true);
        }
        catch
        {
            return Binding.DoNothing;
        }
    }
}

/// <summary>Compares two bound values for equality. Used for radio-style option lists.</summary>
public sealed class EqualityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return Equals(value, parameter);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is true ? parameter ?? Binding.DoNothing : Binding.DoNothing;
    }
}

/// <summary>Returns a resource brush by key given as ConverterParameter. Handy for theme-aware colored text.</summary>
public sealed class ResourceBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (parameter is not string key) return null;
        return Application.Current?.TryFindResource(key);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>Converts a bool to an opacity value (parameter: visible opacity).</summary>
public sealed class BoolToOpacityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? 1.0 : 0.0;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
