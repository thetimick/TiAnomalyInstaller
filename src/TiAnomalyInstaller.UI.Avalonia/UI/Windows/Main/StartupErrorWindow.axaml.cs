using Avalonia.Controls;
using Avalonia.Interactivity;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Windows;

namespace TiAnomalyInstaller.UI.Avalonia.UI.Windows.Main;

public partial class StartupErrorWindow : Window
{
    public StartupErrorWindow() => InitializeComponent();
    public StartupErrorWindow(StartupErrorViewModel viewModel) : this() => DataContext = viewModel;
    private void OnCloseClick(object? sender, RoutedEventArgs args) => Close();
}
