using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.UI.Avalonia.UI.Pages;
using TiAnomalyInstaller.UI.Avalonia.UI.Windows.Main;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages.MainPage;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Windows;

namespace TiAnomalyInstaller.UI.Avalonia.Tests;

public sealed class DependencyRegistrationTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("installer-di-");

    [Fact]
    public void ValidateScopesAndValidateOnBuildSucceed()
    {
        var services = new ServiceCollection();
        Program.ConfigureServices(services, _root.FullName);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        foreach (var type in new[]
        {
            typeof(MainWindow), typeof(MainWindowViewModel),
            typeof(LoadingPage), typeof(LoadingPageViewModel),
            typeof(InitPage), typeof(InitPageViewModel),
            typeof(MainPage), typeof(MainPageViewModel)
        })
        {
            Assert.Equal(ServiceLifetime.Singleton, Assert.Single(services, entry => entry.ServiceType == type).Lifetime);
        }

        Assert.Empty(_root.EnumerateFileSystemInfos());
    }

    [Fact]
    public async Task HostStopsStorageAndDisposesOwnedWatcherAndDownloader()
    {
        var storage = Substitute.For<IStorageService>();
        var watcher = Substitute.For<IWatcherService>();
        var downloader = Substitute.For<IDownloaderService, IDisposable>();

        using (var host = new HostBuilder().ConfigureServices(services =>
        {
            Program.ConfigureServices(services, _root.FullName);
            services.Replace(ServiceDescriptor.Singleton(storage));
            services.Replace(ServiceDescriptor.Singleton<IWatcherService>(_ => watcher));
            services.Replace(ServiceDescriptor.Transient<IDownloaderService>(_ => downloader));
        }).Build())
        {
            await host.StartAsync();
            Assert.Same(watcher, host.Services.GetRequiredService<IWatcherService>());
            Assert.Same(downloader, host.Services.GetRequiredService<IDownloaderService>());
            await host.StopAsync();
            storage.Received(1).Save();
        }

        watcher.Received(1).Dispose();
        ((IDisposable)downloader).Received(1).Dispose();
    }

    public void Dispose() => _root.Delete(recursive: true);
}
