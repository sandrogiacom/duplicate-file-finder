using System.Windows.Media;
using DuplicateFileFinder.Controls;
using DuplicateFileFinder.Models;
using DuplicateFileFinder.Services;

namespace DuplicateFileFinder.ViewModels;

/// <summary>A label/value pair shown in a drop-down list.</summary>
public sealed class OptionItem : ObservableObject
{
    private string _label;

    public OptionItem(string label, object value)
    {
        _label = label;
        Value = value;
    }

    public string Label => _label;
    public object Value { get; }
    public override string ToString() => Label;

    public void SetLabel(string label) => SetProperty(ref _label, label, nameof(Label));
}

/// <summary>An entry of the side navigation.</summary>
public sealed class NavItem : ObservableObject
{
    private bool _isSelected;
    private string _label;

    public NavItem(AppPage page, string label, string iconKey)
    {
        Page = page;
        _label = label;
        Icon = IconResources.Get(iconKey);
    }

    public AppPage Page { get; }
    public string Label => _label;
    public Geometry? Icon { get; }

    public void SetLabel(string label) => SetProperty(ref _label, label, nameof(Label));

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

/// <summary>A commonly used folder on the folder selection panel.</summary>
public sealed class KnownFolderItem : ObservableObject
{
    private readonly LocalizationService _localization;
    private bool _isAdded;

    public KnownFolderItem(KnownFolderDefinition definition, string iconKey, LocalizationService localization)
    {
        _localization = localization;
        Key = definition.Key;
        Name = definition.Name;
        Path = definition.Path;
        Icon = IconResources.Get(iconKey);
        _localization.PropertyChanged += OnLocalizationChanged;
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

    public string ButtonText => _localization[IsAdded ? "FolderAdded" : "FolderAdd"];
    public bool CanAdd => !IsAdded;

    private void OnLocalizationChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == "Item[]") OnPropertyChanged(nameof(ButtonText));
    }
}
