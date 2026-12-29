using System.Windows;
using DuplicateFileFinder.Services;

namespace DuplicateFileFinder.Views;

/// <summary>Shows themed modal dialogs owned by the main window.</summary>
public sealed class DialogService : IDialogService
{
    private readonly Window _owner;

    public DialogService(Window owner) => _owner = owner;

    public bool Confirm(string title, string message, string details, string confirmText, string cancelText, bool danger)
    {
        var dialog = new ConfirmDialog(title, message, details, confirmText, cancelText, danger, showCancel: true)
        {
            Owner = _owner
        };
        return dialog.ShowDialog() == true;
    }

    public void ShowMessage(string title, string message, string details = "", bool danger = false)
    {
        var dialog = new ConfirmDialog(title, message, details, App.Localization["DialogOkButton"], string.Empty, danger, showCancel: false)
        {
            Owner = _owner
        };
        dialog.ShowDialog();
    }
}
