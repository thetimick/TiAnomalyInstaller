// ⠀
// MainWindowViewModel.cs
// TiAnomalyInstaller.UI.Avalonia
// 
// Created by the_timick on 07.02.2026.
// ⠀

using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.UI.Avalonia.Components;
using TiAnomalyInstaller.UI.Avalonia.Components.Interfaces;
using TiAnomalyInstaller.UI.Avalonia.Extensions;
using TiAnomalyInstaller.UI.Avalonia.Services;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages;

namespace TiAnomalyInstaller.UI.Avalonia.ViewModels.Windows;

public partial class MainWindowViewModel : ObservableObject, ILoadable, IDisposable
{
    private readonly INavigationService _navigationService;
    private readonly IStorageService _storageService;
    private readonly IProfileActivationService _profileActivationService;
    private readonly ProfileBackground _background;
    private readonly InitPageViewModel _initPage;
    private readonly ILogger<MainWindowViewModel> _logger;

    [ObservableProperty]
    public partial IImage? BackgroundImage { get; private set; }

    public MainWindowViewModel(
        INavigationService navigationService,
        IStorageService storageService,
        IProfileActivationService profileActivationService,
        ProfileBackground background,
        InitPageViewModel initPage,
        ILogger<MainWindowViewModel> logger)
    {
        _navigationService = navigationService;
        _storageService = storageService;
        _profileActivationService = profileActivationService;
        _background = background;
        _initPage = initPage;
        _logger = logger;

        BackgroundImage = background.Image;
        _background.ImageChanged += SetBackgroundImage;
    }

    public async Task LoadContentAsync(CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var url = _storageService.GetString(StorageServiceKey.ProfileUrl);
        if (url.IsValidUrl())
        {
            try
            {
                await _navigationService.RouteTo(Enums.PageType.Loading, token);
                await _profileActivationService.ActivateAsync(url!, token);
                return;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unable to activate the saved profile");
            }
        }

        token.ThrowIfCancellationRequested();
        if (!string.IsNullOrEmpty(url))
            _initPage.ShowStartupError(url);
        await _navigationService.RouteTo(Enums.PageType.Init, token);
    }

    private void SetBackgroundImage(IImage image) => BackgroundImage = image;

    public void Dispose() => _background.ImageChanged -= SetBackgroundImage;
}
