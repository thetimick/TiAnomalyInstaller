// ⠀
// LoadingPage.axaml.cs
// TiAnomalyInstaller.UI.Avalonia
// 
// Created by the_timick on 01.02.2026.
// ⠀

using Avalonia.Controls;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages;

namespace TiAnomalyInstaller.UI.Avalonia.UI.Pages;

public partial class LoadingPage : UserControl
{
    public LoadingPage(LoadingPageViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
