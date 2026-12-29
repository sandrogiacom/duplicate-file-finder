using System.ComponentModel;
using DuplicateFileFinder.Models;
using DuplicateFileFinder.Services;

namespace DuplicateFileFinder.ViewModels;

/// <summary>
/// A group of identical or similar files. Tracks the selection of its files and exposes the
/// "auto selection" state used by the group check box (keep the best copy, select the rest).
/// </summary>
public sealed class GroupViewModel : ObservableObject, IDisposable
{
    private readonly ScanMode _mode;
    private readonly LocalizationService _localization;
    private bool _suppressEvents;
    private bool _isExpanded;
    private bool? _groupCheckState;
    private int _selectedCount;

    public GroupViewModel(IEnumerable<FileItem> files, FileItem best, ScanMode mode, bool expanded, LocalizationService? localization = null)
    {
        _mode = mode;
        _localization = localization ?? new LocalizationService();
        BestFile = best;
        _isExpanded = expanded;

        var ordered = new List<FileItem> { best };
        ordered.AddRange(files.Where(f => !ReferenceEquals(f, best)));
        Files = ordered;
        TotalSize = ordered.Sum(f => f.Size);
        RecoverableSize = ordered.Where(f => !ReferenceEquals(f, best)).Sum(f => f.Size);

        foreach (FileItem file in ordered)
        {
            file.SetLocalization(_localization);
            file.IsBest = ReferenceEquals(file, best);
            file.PropertyChanged += OnFilePropertyChanged;
        }
        UpdateSelectionState(raiseEvent: false);
    }

    public IReadOnlyList<FileItem> Files { get; }
    public FileItem BestFile { get; }
    public int FilesCount => Files.Count;
    public long TotalSize { get; }

    /// <summary>Space reclaimed if the best copy is kept and every other copy is removed.</summary>
    public long RecoverableSize { get; }

    /// <summary>Name of the recommended copy; also used as the group title.</summary>
    public string Name => BestFile.Name;

    /// <summary>The subtitle shown on group headers, e.g. "3 Files / 3.12 MB".</summary>
    public string HeaderSummary => _mode == ScanMode.DuplicateFiles
        ? _localization.Format("GroupDuplicateSummary", FilesCount, Format.Bytes(TotalSize, _localization.Culture))
        : _localization.Format("GroupSimilarSummary", FilesCount, Format.Bytes(TotalSize, _localization.Culture));

    public void RefreshPresentation()
    {
        OnPropertyChanged(nameof(HeaderSummary));
        foreach (FileItem file in Files) file.RefreshPresentation();
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetProperty(ref _isExpanded, value)) OnPropertyChanged(nameof(ChevronIcon));
        }
    }

    /// <summary>Chevron glyph matching the expanded state.</summary>
    public System.Windows.Media.Geometry? ChevronIcon =>
        Controls.IconResources.Get(_isExpanded ? "IcoChevronDown" : "IcoChevronRight");

    /// <summary>
    /// Empty box: nothing selected. Filled box: every copy except the best one is selected.
    /// Indeterminate: a manual selection that does not match the auto selection.
    /// </summary>
    public bool? GroupCheckState
    {
        get => _groupCheckState;
        private set
        {
            if (_groupCheckState == value) return;
            _groupCheckState = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsAutoSelected));
        }
    }

    public bool IsAutoSelected => GroupCheckState == true;

    public int SelectedCount
    {
        get => _selectedCount;
        private set => SetProperty(ref _selectedCount, value);
    }

    public event EventHandler? SelectionChanged;

    /// <summary>Keeps the best copy and selects every other file in the group.</summary>
    public void ApplyAutoSelection()
    {
        ApplySelection(file => !ReferenceEquals(file, BestFile));
    }

    /// <summary>Clears the selection of every file in the group.</summary>
    public void ClearSelection()
    {
        if (SelectedCount == 0) return;
        ApplySelection(_ => false);
    }

    /// <summary>Select-all box behaviour: auto select when not fully auto selected, otherwise clear.</summary>
    public void ToggleAutoSelection()
    {
        if (GroupCheckState == true) ClearSelection();
        else ApplyAutoSelection();
    }

    private void ApplySelection(Func<FileItem, bool> selector)
    {
        _suppressEvents = true;
        try
        {
            foreach (FileItem file in Files) file.IsSelected = selector(file);
        }
        finally
        {
            _suppressEvents = false;
        }
        UpdateSelectionState(raiseEvent: true);
    }

    private void OnFilePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_suppressEvents || e.PropertyName != nameof(FileItem.IsSelected)) return;
        UpdateSelectionState(raiseEvent: true);
    }

    private void UpdateSelectionState(bool raiseEvent)
    {
        int selected = 0;
        bool matchesAuto = true;
        foreach (FileItem file in Files)
        {
            if (file.IsSelected) selected++;
            bool expected = !ReferenceEquals(file, BestFile);
            if (file.IsSelected != expected) matchesAuto = false;
        }

        SelectedCount = selected;
        GroupCheckState = selected == 0 ? false : matchesAuto ? true : null;

        if (raiseEvent) SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        foreach (FileItem file in Files) file.PropertyChanged -= OnFilePropertyChanged;
    }
}
