using System.Windows;
using System.Windows.Threading;
using DuplicateFileFinder.ViewModels;

namespace DuplicateFileFinder.Views;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _toastTimer;

    public MainWindow()
    {
        InitializeComponent();
        var vm = new MainViewModel(new DialogService(this));
        DataContext = vm;

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _toastTimer.Tick += (_, _) => vm.TickToast();
        _toastTimer.Start();

        Closing += (_, _) =>
        {
            _toastTimer.Stop();
            vm.SaveSettings();
        };
    }
}
