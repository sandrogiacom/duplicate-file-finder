using System.Windows.Media;
using DuplicateFileFinder.Controls;
using DuplicateFileFinder.Models;
using DuplicateFileFinder.Services;

namespace DuplicateFileFinder.ViewModels;

/// <summary>A label/value pair shown in a drop-down list.</summary>
public sealed class OptionItem
{
    public OptionItem(string label, object value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }
    public object Value { get; }
    public override string ToString() => Label;
}

/// <summary>An entry of the side navigation.</summary>
public sealed class NavItem : ObservableObject
{
    private bool _isSelected;

    public NavItem(AppPage page, string label, string iconKey)
    {
        Page = page;
        Label = label;
        Icon = IconResources.Get(iconKey);
    }

    public AppPage Page { get; }
    public string Label { get; }
    public Geometry? Icon { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

/// <summary>A commonly used folder on the folder selection panel.</summary>
public sealed class KnownFolderItem : ObservableObject
{
    private bool _isAdded;

    public KnownFolderItem(KnownFolderDefinition definition, string iconKey)
    {
        Key = definition.Key;
        Name = definition.Name;
        Path = definition.Path;
        Icon = IconResources.Get(iconKey);
    }

    public string Key { get; }
    public string Name { get; }
    public string Path { get; }
    public Geometry? Icon { get; }

    public bool IsAdded
    {
        get => _isAdded;
        set
        {
            if (SetProperty(ref _isAdded, value))
            {
                OnPropertyChanged(nameof(ButtonText));
                OnPropertyChanged(nameof(CanAdd));
            }
        }
    }

    public string ButtonText => IsAdded ? "Added" : "Add";
    public bool CanAdd => !IsAdded;
}
