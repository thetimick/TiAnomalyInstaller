// ⠀
// MainPage.axaml.cs
// TiAnomalyInstaller.UI.Avalonia
// 
// Created by the_timick on 01.02.2026.
// ⠀

using Avalonia.Controls;
using MainPageViewModel = TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages.MainPage.MainPageViewModel;

namespace TiAnomalyInstaller.UI.Avalonia.UI.Pages;

public partial class MainPage : UserControl
{
    public MainPage(MainPageViewModel viewModel)
    {
        InitializeComponent();
        
        DataContext = viewModel;
        Loaded += (_, _) => viewModel.Loaded();
        Unloaded += (_, _) => viewModel.Unloaded();
    }
}
