// ⠀
// MainWindow.cs
// TiAnomalyInstaller.UI.Avalonia
// 
// Created by the_timick on 01.02.2026.
// 

using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Microsoft.Extensions.Logging;
using TiAnomalyInstaller.UI.Avalonia.Services;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages.MainPage;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Windows;

namespace TiAnomalyInstaller.UI.Avalonia.UI.Windows.Main;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private readonly InitPageViewModel _initPageViewModel;
    private readonly MainPageViewModel _mainPageViewModel;
    private readonly ILogger<MainWindow> _logger;
    private readonly CancellationTokenSource _loadCancellation = new();
    private Task? _contentLoad;
    private bool _closing;
    private bool _shutdownComplete;

    public MainWindow(MainWindowViewModel viewModel, InitPageViewModel initPageViewModel, MainPageViewModel mainPageViewModel,
        INavigationService navigationService, IDialogService dialogService, ILogger<MainWindow> logger)
    {
        _viewModel = viewModel;
        _initPageViewModel = initPageViewModel;
        _mainPageViewModel = mainPageViewModel;
        _logger = logger;
        InitializeComponent();
        DataContext = viewModel;
        navigationService.Setup(MainFrame);
        dialogService.Setup(this);
        Loaded += OnWindowLoaded;
        Closing += OnWindowClosing;
    }

    private void OnWindowLoaded(object? sender, RoutedEventArgs e)
    {
        if (!_closing)
            _contentLoad ??= LoadContentAsync(_loadCancellation.Token);
    }

    private async Task LoadContentAsync(CancellationToken token)
    {
        try
        {
            await _viewModel.LoadContentAsync(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unable to load the installer window");
        }
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (e.Cancel || _shutdownComplete)
            return;

        e.Cancel = true;
        if (_closing)
            return;

        _closing = true;
        try
        {
            await Task.WhenAll(_loadCancellation.CancelAsync(), _contentLoad ?? Task.CompletedTask, _initPageViewModel.StopAsync(),
                _mainPageViewModel.StopAsync());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unable to finish installer work during shutdown");
        }
        finally
        {
            _loadCancellation.Dispose();
        }

        // Let Avalonia finish processing the canceled close before closing again.
        await Task.Yield();
        _shutdownComplete = true;
        try
        {
            Close();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unable to close the installer window");
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.Dispose();
        base.OnClosed(e);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        BeginMoveDrag(e);
    }
}
