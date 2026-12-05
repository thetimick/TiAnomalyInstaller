// ⠀
// InitPageViewModel.cs
// TiAnomalyInstaller.UI.Avalonia
// 
// Created by the_timick on 01.02.2026.
// ⠀

using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using TiAnomalyInstaller.AppConstants.Localization;
using TiAnomalyInstaller.UI.Avalonia.Extensions;
using TiAnomalyInstaller.UI.Avalonia.Services;

namespace TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages;

public partial class InitPageViewModel(
    IProfileActivationService profileActivationService,
    ILogger<InitPageViewModel> logger
): ObservableObject {
    private bool _stopping;

    // ────────────────────────────────────────────────
    // Props
    // ────────────────────────────────────────────────
    
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TapOnNextButtonCommand))]
    public partial string Url { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TapOnNextButtonCommand))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; private set; }

    public bool HasError => ErrorMessage is not null;
    public string UrlPlaceholder => Strings.init_profile_url_placeholder;
    public string SaveButtonText => Strings.init_button_save;
    public string LoadingMessage => Strings.init_profile_loading;

    private bool IsNextButtonEnabled => !_stopping && !IsBusy && Url.IsValidUrl();


    partial void OnUrlChanged(string value) => ErrorMessage = null;

    internal void ShowStartupError(string url)
    {
        Url = url;
        ErrorMessage = Strings.init_profile_activation_error;
    }

    internal async Task StopAsync()
    {
        _stopping = true;
        var command = TapOnNextButtonCommand;
        command.NotifyCanExecuteChanged();
        command.Cancel();
        if (command.ExecutionTask is { } operation)
            await operation;
    }
}

// ────────────────────────────────────────────────
// Commands
// ────────────────────────────────────────────────

public partial class InitPageViewModel
{
    [RelayCommand(CanExecute = nameof(IsNextButtonEnabled))]
    private async Task TapOnNextButton(CancellationToken token)
    {
        if (!IsNextButtonEnabled)
            return;

        var url = Url;
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            await profileActivationService.ActivateAsync(url, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unable to activate the profile");
            if (!_stopping && !token.IsCancellationRequested)
                ErrorMessage = Strings.init_profile_activation_error;
        }
        finally
        {
            if (!_stopping)
                IsBusy = false;
        }
    }
    
    [RelayCommand]
    private void TapOnExitButton()
    {
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.TryShutdown();
    }
}
