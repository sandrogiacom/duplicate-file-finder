using System.Windows;
using System.Windows.Media;

namespace DuplicateFileFinder.Views;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string message, string details, string confirmText, string cancelText, bool danger, bool showCancel)
    {
        InitializeComponent();

        TitleText.Text = title;
        MessageText.Text = message;
        MessageText.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
        DetailsText.Text = details;
        DetailsBox.Visibility = string.IsNullOrWhiteSpace(details) ? Visibility.Collapsed : Visibility.Visible;

        ConfirmButton.Content = confirmText;
        ConfirmButton.Style = (Style)FindResource(danger ? "DangerButton" : "PrimaryButton");

        CancelButton.Content = cancelText;
        CancelButton.Visibility = showCancel ? Visibility.Visible : Visibility.Collapsed;

        if (danger)
        {
            DialogIcon.Geometry = (Geometry)FindResource("IcoExclamationTriangleFill");
            IconCircle.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "DangerSoft");
            DialogIcon.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "Danger");
        }
        else
        {
            DialogIcon.Geometry = (Geometry)FindResource("IcoQuestionCircleFill");
        }

        Loaded += (_, _) =>
        {
            if (danger) CancelButton.Focus();
            else ConfirmButton.Focus();
        };
    }

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
