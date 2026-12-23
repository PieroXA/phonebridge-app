using System.Windows;
using System.Windows.Shell;
using System.Windows.Threading;
using PhoneBridge.Desktop.ViewModels;

namespace PhoneBridge.Desktop;

/// <summary>Ventana principal: enlaza el ViewModel, mantiene el temporizador de refresco y los botones de la barra de título.</summary>
public partial class MainWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

        _timer.Tick += (_, _) => viewModel.Tick();
        _timer.Start();

        StateChanged += (_, _) => AdjustForMaximized();
        Closed += (_, _) => _timer.Stop();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(this);

    // Con WindowChrome, al maximizar la ventana se pasa del área visible por el grosor del borde de redimensionado.
    private void AdjustForMaximized() =>
        Root.Margin = WindowState == WindowState.Maximized ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
}
