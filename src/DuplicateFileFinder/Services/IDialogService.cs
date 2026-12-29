namespace DuplicateFileFinder.Services;

/// <summary>Abstraction for modal dialogs so view models stay free of window code.</summary>
public interface IDialogService
{
    /// <summary>Shows a confirmation dialog and returns true when the user confirms.</summary>
    bool Confirm(string title, string message, string details, string confirmText, string cancelText, bool danger);

    /// <summary>Shows an informational dialog with a single OK button.</summary>
    void ShowMessage(string title, string message, string details = "", bool danger = false);
}
