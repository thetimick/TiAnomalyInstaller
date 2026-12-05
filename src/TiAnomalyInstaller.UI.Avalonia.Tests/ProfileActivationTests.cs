using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using RichardSzalay.MockHttp;
using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.Logic.Services.IO;
using TiAnomalyInstaller.UI.Avalonia.Components;
using TiAnomalyInstaller.UI.Avalonia.Services;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages;

namespace TiAnomalyInstaller.UI.Avalonia.Tests;

[Collection("Avalonia Headless")]
public sealed class ProfileActivationTests(HeadlessFixture headless) : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("installer-profile-");

    [Theory]
    [InlineData("1.0.0")]
    [InlineData("9.0.0")]
    public Task ChangedProfileRequiresItsOwnBaseBeforePlay(string oldVersion) => headless.RunAsync(async () =>
    {
        using var handler = new MockHttpMessageHandler();
        handler.Expect(ProfileTestData.Url).Respond("application/yaml", ProfileTestData.Yaml());
        using var client = handler.ToHttpClient();
        var services = ProfileTestData.Configure(_root, client);
        services.Replace(ServiceDescriptor.Singleton(Substitute.For<INavigationService>()));
        using var provider = services.BuildServiceProvider();
        var storage = provider.GetRequiredService<IStorageService>();
        storage.ApplyAndSave(new Dictionary<StorageServiceKey, object?> {
            [StorageServiceKey.ProfileUrl] = "https://example.test/old-profile",
            [StorageServiceKey.Version] = oldVersion
        });
        var paths = provider.GetRequiredService<TiAnomalyInstaller.Logic.Services.Paths.IInstallationPaths>();
        Directory.CreateDirectory(paths.Vanilla);
        Directory.CreateDirectory(paths.Organizer);
        File.WriteAllText(paths.OrganizerExecutable, "fixture");
        await SubmitAsync(provider);
        var state = provider.GetRequiredService<TiAnomalyInstaller.Logic.Orchestrators.Planning.IInstallationStateReader>().Read();
        Assert.True(state.IsIncomplete);
        Assert.Null(state.Version);
        Assert.Equal(oldVersion, storage.GetString(StorageServiceKey.Version));
        var config = provider.GetRequiredService<IConfigService>().Cached!;
        var repairConfig = config with { Archives = new() { Install = [new() { Version = "1.0.0", FileName = "base.zip" }] } };
        Assert.Equal(TiAnomalyInstaller.Logic.Orchestrators.Planning.InstallationMode.Repair,
            new TiAnomalyInstaller.Logic.Orchestrators.Planning.InstallationPlanner().Build(repairConfig, state).Mode);
        var main = provider.GetRequiredService<TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages.MainPage.MainPageViewModel>();
        main.Loaded();
        Assert.False(main.TapOnPlayButtonCommand.CanExecute(null));
    });

    [Fact]
    public Task MainOpensWithTheValidatedProfileAndPersistedExactUrl() => headless.RunAsync(async () =>
    {
        using var handler = new MockHttpMessageHandler();
        handler.Expect(ProfileTestData.Url).Respond("application/yaml", ProfileTestData.Yaml());
        using var client = handler.ToHttpClient();
        var navigation = Substitute.For<INavigationService>();
        var services = ProfileTestData.Configure(_root, client);
        services.Replace(ServiceDescriptor.Singleton(navigation));
        using var provider = services.BuildServiceProvider();
        var storage = provider.GetRequiredService<IStorageService>();
        var config = provider.GetRequiredService<IConfigService>();
        string? savedUrlOnMain = null;
        string? activeTitleOnMain = null;
        navigation.When(service => service.RouteTo(Enums.PageType.Main, Arg.Any<CancellationToken>()))
            .Do(_ =>
            {
                storage.Reload();
                savedUrlOnMain = storage.GetString(StorageServiceKey.ProfileUrl);
                activeTitleOnMain = config.Cached?.Metadata.Title;
            });

        await SubmitAsync(provider);

        Assert.Equal(ProfileTestData.Url, savedUrlOnMain);
        Assert.Equal("Local test profile", activeTitleOnMain);
        handler.VerifyNoOutstandingExpectation();
    });

    [Fact]
    public Task InvalidProfilePreservesTheSavedUrlAndDoesNotOpenMain() => headless.RunAsync(async () =>
    {
        const string savedUrl = "https://example.test/previous";
        using var handler = new MockHttpMessageHandler();
        handler.Expect(ProfileTestData.Url).Respond("application/yaml", "{}");
        using var client = handler.ToHttpClient();
        var navigation = Substitute.For<INavigationService>();
        var services = ProfileTestData.Configure(_root, client);
        services.Replace(ServiceDescriptor.Singleton(navigation));
        using var provider = services.BuildServiceProvider();
        var storage = provider.GetRequiredService<IStorageService>();
        storage.ApplyAndSave(new Dictionary<StorageServiceKey, object?> { [StorageServiceKey.ProfileUrl] = savedUrl });

        await SubmitAsync(provider);

        storage.Reload();
        Assert.Equal(savedUrl, storage.GetString(StorageServiceKey.ProfileUrl));
        Assert.Null(provider.GetRequiredService<IConfigService>().Cached);
        _ = navigation.DidNotReceive().RouteTo(Enums.PageType.Main, Arg.Any<CancellationToken>());
        handler.VerifyNoOutstandingExpectation();
    });

    [Fact]
    public Task SaveFailureDoesNotPublishProfileOrOpenMain() => headless.RunAsync(async () =>
    {
        using var handler = new MockHttpMessageHandler();
        handler.Expect(ProfileTestData.Url).Respond("application/yaml", ProfileTestData.Yaml());
        using var client = handler.ToHttpClient();
        var navigation = Substitute.For<INavigationService>();
        var writer = Substitute.For<IAtomicFileWriter>();
        writer.When(service => service.Write(Arg.Any<string>(), Arg.Any<string>()))
            .Do(_ => throw new IOException("Storage is unavailable"));
        var services = ProfileTestData.Configure(_root, client);
        services.Replace(ServiceDescriptor.Singleton(navigation));
        services.Replace(ServiceDescriptor.Singleton(writer));
        using var provider = services.BuildServiceProvider();
        var storage = provider.GetRequiredService<IStorageService>();

        await SubmitAsync(provider);
        storage.Reload();

        Assert.Null(storage.GetString(StorageServiceKey.ProfileUrl));
        Assert.Null(provider.GetRequiredService<IConfigService>().Cached);
        _ = navigation.DidNotReceive().RouteTo(Enums.PageType.Main, Arg.Any<CancellationToken>());
        handler.VerifyNoOutstandingExpectation();
    });

    private static Task SubmitAsync(ServiceProvider provider)
    {
        var viewModel = provider.GetRequiredService<InitPageViewModel>();
        viewModel.Url = ProfileTestData.Url;
        return viewModel.TapOnNextButtonCommand.ExecuteAsync(null);
    }

    public void Dispose() => _root.Delete(recursive: true);
}

internal static class ProfileTestData
{
    public const string Url = "https://EXAMPLE.test:443/profile.yml?name=%41";

    public static ServiceCollection Configure(DirectoryInfo root, HttpClient client)
    {
        var services = new ServiceCollection();
        Program.ConfigureServices(services, root.FullName);
        services.Replace(ServiceDescriptor.Singleton(client));
        services.Replace(ServiceDescriptor.Singleton(Substitute.For<IWatcherService>()));
        return services;
    }

    public static string Yaml(string? imageUrl = null) => $$"""
        schema_version: 1.0
        metadata:
          title: Local test profile
          profile: Default
          latest_version: 1.0.0
        visual:
          background_image: {{imageUrl ?? "null"}}
        size:
          download_bytes: 0
          install_bytes: 0
        archives:
          install: []
          patch: []
        """;
}
