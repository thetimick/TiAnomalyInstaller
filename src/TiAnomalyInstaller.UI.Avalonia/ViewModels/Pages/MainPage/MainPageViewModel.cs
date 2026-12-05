// ⠀
// MainPageViewModel.cs
// TiAnomalyInstaller.UI.Avalonia
// 
// Created by the_timick on 02.01.2026.
// ⠀

using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Humanizer;
using Microsoft.Extensions.Logging;
using MsBox.Avalonia.Enums;
using TiAnomalyInstaller.AppConstants;
using TiAnomalyInstaller.AppConstants.Localization;
using TiAnomalyInstaller.Logic.Orchestrators;
using TiAnomalyInstaller.Logic.Orchestrators.Entities;
using TiAnomalyInstaller.Logic.Orchestrators.Planning;
using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.Logic.Services.Entities;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Services;
using TiAnomalyInstaller.UI.Avalonia.Extensions;
using TiAnomalyInstaller.UI.Avalonia.Services;

namespace TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages.MainPage;

public partial class MainPageViewModel(
    IDialogService dialogService,
    IInstallationStateReader stateReader,
    IConfigService configService,
    IPlayingService playingService,
    IWatcherService watcherService,
    ICleanupService cleanupService,
    ILinkService linkService,
    IPlayOrchestrator playOrchestrator,
    IInstallOrchestrator installOrchestrator,
    IInstallationPaths paths,
    IInstallationPathPolicy pathPolicy,
    IUiDispatcher dispatcher,
    ILogger<MainPageViewModel> logger
): ObservableObject {
    // ────────────────────────────────────────────────
    // Props
    // ────────────────────────────────────────────────

    // ─────────────── Public ───────────────

    [ObservableProperty]
    public partial MainPageViewModelType ViewModelType { get; set; } = MainPageViewModelType.None;
    
    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;
    [ObservableProperty]
    public partial string InstallButtonTitle { get; set; } = Strings.mw_button_update;
    [ObservableProperty]
    public partial string CancelButtonTitle { get; set; } = Strings.mw_button_exit;

    [ObservableProperty]
    public partial string? MainProgressBarTitle { get; set; } = null;
    
    [ObservableProperty]
    public partial ObservableCollection<ProgressBarEntity> ProgressBarList { get; set; } = [];

    public bool IsDeleteButtonEnabled => CanRunOperation(MainPageOperation.Delete);
    
     // ─────────────── Private ───────────────

    /// <summary>
    /// Игра установлена и готова к запуску
    /// </summary>
    private bool IsPlayingAvailable => ViewModelType == MainPageViewModelType.PlayAvailable;
    
    /// <summary>
    /// Доступна новая версия
    /// </summary>
    private bool IsNewVersionAvailable => ViewModelType == MainPageViewModelType.UpdateAvailable;

    private bool IsPlayButtonEnabled => CanRunOperation(MainPageOperation.Play);
    private bool IsInstallButtonEnabled => CanRunOperation(MainPageOperation.Install);
    private bool IsCancelButtonEnabled => !_isStopping && ViewModelType != MainPageViewModelType.Cancelling;

    private static IClassicDesktopStyleApplicationLifetime? Lifetime =>
        Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;

    private RemoteConfigEntity _config = null!;
    private bool _isLoaded;
    private bool _isStopping;
    private EventHandler<string>? _folderChanged;

    private CancellationTokenSource? _tokenSource;
    private Task? _cancellationTask;
    private Task? _operationTask;
    
    // ────────────────────────────────────────────────
    // Lifecycle
    // ────────────────────────────────────────────────
    
    public void Loaded()
    {
        if (_isLoaded || _isStopping)
            return;

        try
        {
            _config = configService.Cached ?? throw new InvalidOperationException("The profile is unavailable.");
            watcherService.Start(paths.Root, Constants.Vanilla, Constants.Organizer);
            _isLoaded = true;
            SubscribeToFolderChanges();
            playingService.StateChanged += OnPlayingStateChanged;
            Title = _config.Metadata.Title;
            UpdateViewModelType();
        }
        catch (Exception ex)
        {
            Unloaded();
            _ = ReportBackgroundErrorAsync(ex);
        }
    }

    public void Unloaded()
    {
        if (!_isLoaded)
            return;

        _isLoaded = false;
        watcherService.FolderAppeared -= _folderChanged;
        watcherService.FolderDisappeared -= _folderChanged;
        _folderChanged = null;
        playingService.StateChanged -= OnPlayingStateChanged;
        watcherService.Stop();
        NotifyOperationCommands();
    }

    internal async Task StopAsync()
    {
        _isStopping = true;
        Unloaded();
        if (_tokenSource is { } tokenSource)
            await (_cancellationTask ??= RequestCancellationAsync(tokenSource));

        if (_operationTask is { } operation)
            await operation;
    }

    // ────────────────────────────────────────────────
    // Commands
    // ────────────────────────────────────────────────
    
    [RelayCommand(CanExecute = nameof(IsPlayButtonEnabled))]
    private Task TapOnPlayButton() => RunExclusiveAsync(PlayAsync, MainPageOperation.Play);

    private async Task PlayAsync(CancellationToken token)
    {
        playOrchestrator.Handler += Handler;
        try
        {
            await playOrchestrator.StartAsync(token);
        }
        finally
        {
            playOrchestrator.Handler -= Handler;
            if (_isLoaded)
                Lifetime?.MainWindow?.WindowState = WindowState.Normal;
        }

        void Handler(object? sender, PlayEventArgs args) => dispatcher.Post(() =>
        {
            if (!CanReportProgress(token))
                return;
            Lifetime?.MainWindow?.WindowState = args.IsCompleted ? WindowState.Normal : WindowState.Minimized;
            MainProgressBarTitle = args.Message;
        });
    }
    
    [RelayCommand(CanExecute = nameof(IsInstallButtonEnabled))]
    private Task TapOnInstallButton() => RunExclusiveAsync(InstallAsync, MainPageOperation.Install);

    private async Task InstallAsync(CancellationToken token)
    {
        installOrchestrator.Handler += Handler;
        try
        {
            await installOrchestrator.StartAsync(token);
        }
        finally
        {
            installOrchestrator.Handler -= Handler;
        }

        void Handler(object? sender, InstallEventArgs args) => dispatcher.Post(() =>
        {
            if (CanReportProgress(token))
                UpdateInstallProgress(args);
        });
    }

    private void UpdateInstallProgress(InstallEventArgs args)
    {
        switch (args.Type)
        {
            case InstallEventArgs.InstallType.Hash:
            case InstallEventArgs.InstallType.Download:
            case InstallEventArgs.InstallType.Unpack:
            case InstallEventArgs.InstallType.Merge:
                var entity = new ProgressBarEntity(args.Identifier, args.Title, args.Value, args.IsIndeterminate);
                if (ProgressBarList.FindIndex(e => e.Identifier == args.Identifier) is { } index)
                    ProgressBarList[index] = entity;
                else
                    ProgressBarList.Add(entity);
            break;

            case InstallEventArgs.InstallType.Complete:
                if (ProgressBarList.FindIndex(e => e.Identifier == args.Identifier) is { } rIndex)
                    ProgressBarList.RemoveAt(rIndex);
            break;

            default:
                throw new ArgumentOutOfRangeException(nameof(args));
        }
    }

    [RelayCommand]
    private async Task TapOnCreateShortcutMenuButton(ShortcutType type)
    {
        if (Environment.ProcessPath is not  { } file)
            return;

        try
        {
            if (type != ShortcutType.Desktop)
                throw new ArgumentOutOfRangeException(nameof(type), type, null);

            var title = _config.Metadata.Title;
            if (title.IndexOfAny(['/', '\\']) >= 0)
                throw new ArgumentException("The profile title contains a directory separator.", nameof(title));

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            var lnk = Path.Combine(desktop, $"S.T.A.L.K.E.R. Anomaly {title}.lnk");
            pathPolicy.EnsureContained(desktop, lnk);
            if (File.Exists(lnk))
                File.Delete(lnk);
            pathPolicy.EnsureContained(desktop, lnk);
            linkService.Make(file, lnk);
        }
        catch (Exception ex)
        {
            await dialogService.ShowErrorAsync(ex);
        }
    }
    
    [RelayCommand]
    private async Task TapOnOpenFolderMenuButton(OpenType open)
    {
        try
        {
            var path = open switch {
                OpenType.Vanilla => paths.Vanilla,
                OpenType.Organizer => paths.Organizer,
                OpenType.Storage => paths.Storage,
                OpenType.Log => Path.Combine(paths.Storage, Constants.Files.LogName),
                _ => throw new ArgumentOutOfRangeException(nameof(open), open, null)
            };
            pathPolicy.EnsureContained(paths.Root, path);
            Process.Start(new ProcessStartInfo("explorer.exe") {
                ArgumentList = { path }
            });
        }
        catch (Exception ex)
        {
            await dialogService.ShowErrorAsync(ex);
        }
    }

    [RelayCommand(CanExecute = nameof(IsDeleteButtonEnabled))]
    private async Task TapOnDeleteMenuButton(DeleteType type)
    {
        if (!IsDeleteButtonEnabled ||
            await dialogService.ShowQuestionAsync(Strings.mw_alert_question_delete) != ButtonResult.Yes)
            return;

        await RunExclusiveAsync(token => DeleteAsync(type, token), MainPageOperation.Delete);
    }

    private async Task DeleteAsync(DeleteType type, CancellationToken token)
    {
        switch (type)
        {
            case DeleteType.Game:
                await cleanupService.RemoveGameAsync(token);
            break;
            case DeleteType.Archives:
                await cleanupService.RemoveArchivesAsync(token);
            break;
            case DeleteType.All:
                await cleanupService.RemoveGameAsync(token);
                await cleanupService.RemoveArchivesAsync(token);
            break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, null);
        }
    }
    
    [RelayCommand(CanExecute = nameof(IsCancelButtonEnabled))]
    private async Task TapOnCloseButton()
    {
        if (!IsCancelButtonEnabled)
            return;

        if (_tokenSource is { } tokenSource)
        {
            SetViewModelType(MainPageViewModelType.Cancelling);
            _cancellationTask = RequestCancellationAsync(tokenSource);
            await _cancellationTask;
            return;
        }

        Lifetime?.TryShutdown();
    }
}

// ────────────────────────────────────────────────
// Private Methods
// ────────────────────────────────────────────────

public partial class MainPageViewModel
{
    private bool CanRunOperation(MainPageOperation operation) =>
        _isLoaded && _tokenSource is null && !playingService.IsRunning && operation switch
        {
            MainPageOperation.Install => ViewModelType is MainPageViewModelType.InstallAvailable or MainPageViewModelType.UpdateAvailable,
            MainPageOperation.Play => IsPlayingAvailable,
            MainPageOperation.Delete => true,
            _ => false
        };

    private Task RunExclusiveAsync(Func<CancellationToken, Task> action, MainPageOperation operation)
    {
        if (!CanRunOperation(operation))
            return Task.CompletedTask;

        _operationTask = PerformExclusiveOperationAsync(action);
        return _operationTask;
    }

    private async Task PerformExclusiveOperationAsync(Func<CancellationToken, Task> action)
    {
        using var tokenSource = new CancellationTokenSource();
        _tokenSource = tokenSource;

        try
        {
            SetViewModelType(MainPageViewModelType.InProgress);
            await action(tokenSource.Token);
        }
        catch (OperationCanceledException) when (tokenSource.IsCancellationRequested)
        {
            LogInfo(Strings.mw_alert_operation_cancelled);
            if (_isLoaded)
                await dialogService.ShowInfoAsync(Strings.mw_alert_operation_cancelled);
        }
        catch (Exception ex)
        {
            if (_isLoaded)
                await dialogService.ShowErrorAsync(ex);
            else
                logger.LogError(ex, "Installer operation failed during shutdown");
        }
        finally
        {
            try
            {
                if (_cancellationTask is { } cancellationTask)
                    await cancellationTask;
            }
            finally
            {
                _cancellationTask = null;
                _tokenSource = null;
                ProgressBarList.Clear();
                UpdateViewModelType();
            }
        }
    }

    private async Task RequestCancellationAsync(CancellationTokenSource tokenSource)
    {
        try
        {
            await tokenSource.CancelAsync();
        }
        catch (Exception ex)
        {
            if (_isLoaded)
                await dialogService.ShowErrorAsync(ex);
            else
                logger.LogError(ex, "Installer cancellation failed during shutdown");
        }
    }

    private async Task ReportBackgroundErrorAsync(Exception error)
    {
        try
        {
            await dialogService.ShowErrorAsync(error);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unable to show an installer error");
        }
    }

    private bool CanReportProgress(CancellationToken token) =>
        _isLoaded && _tokenSource?.Token == token && ViewModelType == MainPageViewModelType.InProgress;

    private void SubscribeToFolderChanges()
    {
        EventHandler<string>? subscription = null;
        subscription = (_, folder) =>
        {
            if (!string.Equals(folder, Constants.Vanilla, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(folder, Constants.Organizer, StringComparison.OrdinalIgnoreCase))
                return;

            dispatcher.Post(() =>
            {
                if (ReferenceEquals(_folderChanged, subscription))
                    UpdateViewModelType();
            });
        };
        _folderChanged = subscription;
        watcherService.FolderAppeared += subscription;
        watcherService.FolderDisappeared += subscription;
    }

    private void OnPlayingStateChanged(object? sender, EventArgs args) => dispatcher.Post(UpdateViewModelType);

    private void UpdateViewModelType()
    {
        if (!_isLoaded || _tokenSource is not null)
            return;

        InstallationState state;
        try
        {
            state = stateReader.Read();
        }
        catch (Exception ex)
        {
            SetViewModelType(MainPageViewModelType.None);
            _ = ReportBackgroundErrorAsync(ex);
            return;
        }

        SetViewModelType(!state.IsIncomplete && state.HasVanilla && state.HasOrganizer && state.HasOrganizerExecutable
            ? SemanticVersioning.Version.TryParse(state.Version, out var currentVersion) &&
              SemanticVersioning.Version.TryParse(_config.Metadata.LatestVersion, out var latestVersion) && currentVersion == latestVersion
                ? MainPageViewModelType.PlayAvailable
                : MainPageViewModelType.UpdateAvailable
            : MainPageViewModelType.InstallAvailable, state.Version);
    }

    private void SetViewModelType(MainPageViewModelType type, string? currentVersion = null)
    {
        var oldValue = ViewModelType;
        ViewModelType = type;
        UpdateTitles(currentVersion);
        NotifyOperationCommands();
        if (oldValue != type)
            LogInfo($"ViewModelType changed from {oldValue} to {type}");
    }
    
    private void UpdateTitles(string? currentVersion)
    {
        InstallButtonTitle = IsPlayingAvailable || IsNewVersionAvailable 
            ? Strings.mw_button_update 
            : Strings.mw_button_install;
        CancelButtonTitle = ViewModelType is MainPageViewModelType.InProgress or MainPageViewModelType.Cancelling
            ? Strings.mw_button_cancel
            : Strings.mw_button_exit;
        
        if (ViewModelType == MainPageViewModelType.Cancelling)
            ProgressBarList.Clear();

        if (ViewModelType == MainPageViewModelType.Cancelling)
            MainProgressBarTitle = Strings.mw_progress_title_cancelling;
        else if (ViewModelType is MainPageViewModelType.None or MainPageViewModelType.InProgress)
            MainProgressBarTitle = null;
        else if (IsNewVersionAvailable)
            MainProgressBarTitle = string.Format(Strings.mw_progress_title_update_available, currentVersion, _config.Metadata.LatestVersion);
        else if (IsPlayingAvailable)
            MainProgressBarTitle = Strings.mw_progress_title_play_available;
        else
            MainProgressBarTitle = string.Format(
                Strings.mw_progress_title_install_version,
                _config.Metadata.LatestVersion
            );

    }

    private void NotifyOperationCommands()
    {
        OnPropertyChanged(nameof(IsDeleteButtonEnabled));
        TapOnPlayButtonCommand.NotifyCanExecuteChanged();
        TapOnInstallButtonCommand.NotifyCanExecuteChanged();
        TapOnDeleteMenuButtonCommand.NotifyCanExecuteChanged();
        TapOnCloseButtonCommand.NotifyCanExecuteChanged();
    }
}
