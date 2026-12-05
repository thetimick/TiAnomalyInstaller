// ⠀
// Program+ConfigureServices.cs
// TiAnomalyInstaller.UI.Avalonia
// 
// Created by the_timick on 09.01.2026.
// ⠀

using System;
using TiAnomalyInstaller.Logic.Services.IO;
using TiAnomalyInstaller.Logic.Orchestrators.Planning;
using FluentAvalonia.UI.Controls;
using Microsoft.Extensions.DependencyInjection;
using TiAnomalyInstaller.Logic.Orchestrators;
using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Processes;
using TiAnomalyInstaller.Logic.Services.Providers;
using TiAnomalyInstaller.Logic.Services.Services;
using TiAnomalyInstaller.Logic.Services.Services.SevenZip;
using TiAnomalyInstaller.Logic.Services.Validation;
using TiAnomalyInstaller.UI.Avalonia.Services;
using TiAnomalyInstaller.UI.Avalonia.UI.Pages;
using TiAnomalyInstaller.UI.Avalonia.UI.Windows.Main;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Windows;
using InitPageViewModel = TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages.InitPageViewModel;
using MainPageViewModel = TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages.MainPage.MainPageViewModel;

namespace TiAnomalyInstaller.UI.Avalonia;

public static partial class Program
{
    public static void ConfigureServices(IServiceCollection collection, string? installationRoot = null)
    {
        var paths = new InstallationPaths(installationRoot ?? Environment.CurrentDirectory);
        collection.AddSingleton<IInstallationPaths>(paths);
        collection.AddSingleton<IInstallationPathPolicy>(new InstallationPathPolicy(paths));
        collection.AddLogging();

        HttpClientRegistration.AddInstallerHttpClients(collection);
        
        // Internal
        collection.AddHostedService<AppService>();
        
        // Services
        collection.AddSingleton<IPlayOrchestrator, PlayOrchestrator>();
        collection.AddSingleton<IInstallOrchestrator, InstallOrchestrator>();
        collection.AddSingleton<IInstallationPlanner, InstallationPlanner>();
        collection.AddSingleton<IInstallationStateReader, InstallationStateReader>();
        collection.AddSingleton<IRequiredSpaceEstimator, RequiredSpaceEstimator>();
        collection.AddSingleton<IDiskSpaceProvider, DiskSpaceProvider>();
        collection.AddSingleton<IConfigService, ConfigService>();
        collection.AddSingleton<IRemoteConfigValidator, RemoteConfigValidator>();
        collection.AddSingleton<IHashCheckerService, HashCheckerService>();
        collection.AddSingleton<IInMemoryStorageService, InMemoryStorageService>();
        collection.AddSingleton<ITransferService, TransferService>();
        collection.AddSingleton<IOrganizerService, OrganizerService>();
        collection.AddSingleton<IProcessLauncher, SystemProcessLauncher>();
        collection.AddSingleton<IPlayingService, PlayingService>();
        collection.AddSingleton<IWatcherService, WatcherService>();
        collection.AddSingleton<IStorageService, StorageService>();
        collection.AddSingleton<IAtomicFileOperations, AtomicFileOperations>();
        collection.AddSingleton<IAtomicFileWriter, AtomicFileWriter>();
        collection.AddSingleton<IInternetAvailabilityService, InternetAvailabilityService>();
        collection.AddSingleton<ISharpSevenZipExtractorFactory, SharpSevenZipExtractorFactory>();
        collection.AddSingleton<ISevenZipService, SevenZipService>();
        collection.AddSingleton<ICleanupService, CleanupService>();
        collection.AddSingleton<ILinkService, LinkService>();
        
        collection.AddTransient<IDownloaderService, DownloaderService>();

        // Providers
        collection.AddSingleton<IUrlProvider, UrlProvider>();
        
        // UI
        collection.AddSingleton<IFANavigationPageFactory, NavigationPageFactory>();
        collection.AddSingleton<INavigationService, NavigationService>();
        collection.AddSingleton<IDialogService, DialogService>();
        collection.AddSingleton<IUiDispatcher, AvaloniaUiDispatcher>();
        collection.AddSingleton<IProfileActivationService, ProfileActivationService>();
        collection.AddSingleton<ProfileBackground>();
        
        collection.AddSingleton<App>();
        
        collection.AddSingleton<MainWindow>();
        collection.AddSingleton<MainWindowViewModel>();
        
        collection.AddSingleton<LoadingPage>();
        collection.AddSingleton<LoadingPageViewModel>();
        
        collection.AddSingleton<InitPage>();
        collection.AddSingleton<InitPageViewModel>();
        
        collection.AddSingleton<MainPage>();
        collection.AddSingleton<MainPageViewModel>();
    }
}
