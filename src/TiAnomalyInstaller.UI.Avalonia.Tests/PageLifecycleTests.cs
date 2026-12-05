using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using TiAnomalyInstaller.Logic.Orchestrators;
using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.Logic.Services.Entities;
using TiAnomalyInstaller.UI.Avalonia.Components;
using TiAnomalyInstaller.UI.Avalonia.Services;
using TiAnomalyInstaller.UI.Avalonia.UI.Pages;
using TiAnomalyInstaller.UI.Avalonia.UI.Windows.Main;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages.MainPage;

namespace TiAnomalyInstaller.UI.Avalonia.Tests;

public static class HeadlessAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

[CollectionDefinition("Avalonia Headless")]
public sealed class HeadlessCollection : ICollectionFixture<HeadlessFixture>;

public sealed class HeadlessFixture : IDisposable
{
    private readonly HeadlessUnitTestSession _session = HeadlessUnitTestSession.StartNew(
        typeof(HeadlessAppBuilder), AvaloniaTestIsolationLevel.PerAssembly);

    public Task RunAsync(Func<Task> test) => _session.Dispatch(async () =>
    {
        await test();
        return true;
    }, CancellationToken.None);

    public void Dispose() => _session.Dispose();
}

[Collection("Avalonia Headless")]
[Trait("Category", "Headless")]
public sealed class PageLifecycleTests(HeadlessFixture headless) : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("installer-headless-");

    [Fact]
    public Task LoadingInitAndMainResolveFromRootAndReattachCleanly() => headless.RunAsync(async () =>
    {
        var config = Substitute.For<IConfigService>();
        config.Cached.Returns(new RemoteConfigEntity
        {
            Metadata = new() { Title = "Test profile", LatestVersion = "1.0.0" },
            Size = new()
        });
        var watcher = Substitute.For<IWatcherService>();
        var services = new ServiceCollection();
        Program.ConfigureServices(services, _root.FullName);
        services.Replace(ServiceDescriptor.Singleton(config));
        services.Replace(ServiceDescriptor.Singleton(watcher));
        using var provider = BuildProvider(services);

        var navigation = provider.GetRequiredService<INavigationService>();
        var frame = new FAFrame();
        var window = new Window { Content = frame };
        navigation.Setup(frame);
        window.Show();
        try
        {
            await navigation.RouteTo(Enums.PageType.Loading);
            AssertPage<LoadingPage, LoadingPageViewModel>(provider, frame);
            await navigation.RouteTo(Enums.PageType.Init);
            AssertPage<InitPage, InitPageViewModel>(provider, frame);
            await navigation.RouteTo(Enums.PageType.Main);
            var main = AssertPage<MainPage, MainPageViewModel>(provider, frame);
            Dispatcher.UIThread.RunJobs();
            await navigation.RouteTo(Enums.PageType.Main);
            Dispatcher.UIThread.RunJobs();
            watcher.Received(1).Start(_root.FullName, "Vanilla", "Organizer");

            await navigation.RouteTo(Enums.PageType.Loading);
            Dispatcher.UIThread.RunJobs();
            watcher.Received(1).Stop();
            await navigation.RouteTo(Enums.PageType.Main);
            Assert.Same(main, frame.Content);
            Dispatcher.UIThread.RunJobs();
            watcher.Received(2).Start(_root.FullName, "Vanilla", "Organizer");
        }
        finally
        {
            window.Close();
        }

        Dispatcher.UIThread.RunJobs();
        watcher.Received(2).Stop();
    });

    [Fact]
    public Task ClosingWindowCancelsAndAwaitsSingleStartupLoad() => headless.RunAsync(async () =>
    {
        const string url = "https://example.test/profile";
        var storage = Substitute.For<IStorageService>();
        storage.GetString(StorageServiceKey.ProfileUrl).Returns(url);
        var config = Substitute.For<IConfigService>();
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var unwound = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        config.ActivateRemoteConfigAsync(url, Arg.Any<Action<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => LoadProfileAsync(call.Arg<CancellationToken>()));
        async Task<RemoteConfigEntity> LoadProfileAsync(CancellationToken token)
        {
            started.TrySetResult(token);
            try
            {
                await Task.Delay(Timeout.Infinite, token).WaitAsync(TimeSpan.FromSeconds(10));
                throw new InvalidOperationException("The startup delay must be canceled.");
            }
            finally
            {
                unwound.TrySetResult();
                await release.Task;
            }
        }
        var services = new ServiceCollection();
        Program.ConfigureServices(services, _root.FullName);
        services.Replace(ServiceDescriptor.Singleton(storage));
        services.Replace(ServiceDescriptor.Singleton(config));
        using var provider = BuildProvider(services);
        var window = provider.GetRequiredService<MainWindow>();
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();

        window.Show();
        CancellationToken token;
        try
        {
            token = await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            window.RaiseEvent(new RoutedEventArgs(Control.LoadedEvent));
            Assert.True(token.CanBeCanceled);
            window.Close();
            await unwound.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.True(token.IsCancellationRequested);
            Assert.False(closed.Task.IsCompleted);
            _ = config.Received(1).ActivateRemoteConfigAsync(url, Arg.Any<Action<string>>(), Arg.Any<CancellationToken>());
        }
        finally
        {
            release.TrySetResult();
            window.Close();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }

        Assert.Throws<ObjectDisposedException>(() => token.WaitHandle);
    });

    [Fact]
    public Task ClosingWindowWaitsForActiveInstallAndPreventsLateMainPageLoad() => headless.RunAsync(async () =>
    {
        var config = Substitute.For<IConfigService>();
        config.Cached.Returns(new RemoteConfigEntity
        {
            Metadata = new() { Title = "Test profile", LatestVersion = "1.0.0" },
            Size = new()
        });
        var watcher = Substitute.For<IWatcherService>();
        var install = Substitute.For<IInstallOrchestrator>();
        var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken token = default;
        install.StartAsync(Arg.Any<CancellationToken>()).Returns(async call =>
        {
            token = call.Arg<CancellationToken>();
            try
            {
                await Task.Delay(Timeout.Infinite, token).WaitAsync(TimeSpan.FromSeconds(10));
            }
            finally
            {
                requested.TrySetResult();
                await release.Task;
            }
        });
        var services = new ServiceCollection();
        Program.ConfigureServices(services, _root.FullName);
        services.Replace(ServiceDescriptor.Singleton(config));
        services.Replace(ServiceDescriptor.Singleton(watcher));
        services.Replace(ServiceDescriptor.Singleton(install));
        using var provider = BuildProvider(services);
        var window = provider.GetRequiredService<MainWindow>();
        var viewModel = provider.GetRequiredService<MainPageViewModel>();
        var frame = window.FindControl<FAFrame>("MainFrame")!;
        var initShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        frame.Navigated += (_, _) =>
        {
            if (frame.Content is InitPage)
                initShown.TrySetResult();
        };
        window.Closed += (_, _) => closed.TrySetResult();
        window.Show();
        try
        {
            await initShown.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await provider.GetRequiredService<INavigationService>().RouteTo(Enums.PageType.Main);
            Dispatcher.UIThread.RunJobs();
            Assert.True(viewModel.TapOnInstallButtonCommand.CanExecute(null));
            var operation = viewModel.TapOnInstallButtonCommand.ExecuteAsync(null);

            window.Close();
            await requested.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.True(token.IsCancellationRequested);
            Assert.False(closed.Task.IsCompleted);
            Assert.False(operation.IsCompleted);
            viewModel.Loaded();
            watcher.Received(1).Start(_root.FullName, "Vanilla", "Organizer");
            watcher.Received(1).Stop();
        }
        finally
        {
            viewModel.Unloaded();
            release.TrySetResult();
            window.Close();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }

        Assert.Throws<ObjectDisposedException>(() => token.WaitHandle);
    });

    private static ServiceProvider BuildProvider(IServiceCollection services) =>
        services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    private static TPage AssertPage<TPage, TViewModel>(ServiceProvider provider, FAFrame frame)
        where TPage : UserControl
        where TViewModel : class
    {
        var page = Assert.IsType<TPage>(frame.Content);
        Assert.Same(provider.GetRequiredService<TPage>(), page);
        Assert.Same(provider.GetRequiredService<TViewModel>(), page.DataContext);
        return page;
    }

    public void Dispose() => _root.Delete(recursive: true);
}
