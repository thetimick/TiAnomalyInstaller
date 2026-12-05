using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TiAnomalyInstaller.Logic.Services.Providers;
using RichardSzalay.MockHttp;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public class DownloaderCancellationTests
{
    [Fact]
    public async Task CancellationDuringResolverHttpDoesNotStartDownload()
    {
        using var root = new Helpers.TemporaryDirectory();
        var paths = new Paths.InstallationPaths(root.Path);
        var handler = new WaitingHandler();
        using var client = new HttpClient(handler);
        var resolver = new UrlProvider(client, NullLogger<UrlProvider>.Instance);
        using var downloader = new DownloaderService(resolver, NullLogger<DownloaderService>.Instance,
            paths, new Paths.InstallationPathPolicy(paths));
        using var cts = new CancellationTokenSource();
        var target = Path.Combine(paths.Downloads, "archive.zip");
        var download = downloader.DownloadFileAsync("https://disk.yandex.ru/d/test", target, cts.Token);
        await handler.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();
        Func<Task> wait = () => download;
        await wait.Should().ThrowAsync<OperationCanceledException>();
        Directory.Exists(paths.Downloads).Should().BeFalse();
    }
    [Fact]
    public async Task PreCancelledDownloadDoesNotResolveOrWrite()
    {
        var resolver = Substitute.For<IUrlProvider>();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var paths = new Paths.InstallationPaths(Path.GetTempPath());
        using var downloader = new DownloaderService(resolver, NullLogger<DownloaderService>.Instance, paths, new Paths.InstallationPathPolicy(paths));
        Func<Task> run = () => downloader.DownloadFileAsync("https://example.test/a", "unused", cts.Token);
        await run.Should().ThrowAsync<OperationCanceledException>();
        await resolver.DidNotReceiveWithAnyArgs().ObtainUrl(default!, default);
    }

    [Fact]
    public async Task ProfileCancellationReachesHttp()
    {
        var handler = new WaitingHandler();
        var validator = Substitute.For<Validation.IRemoteConfigValidator>();
        var config = new ConfigService(new HttpClient(handler), NullLogger<ConfigService>.Instance, validator);
        using var cts = new CancellationTokenSource();
        var task = config.ObtainRemoteConfigAsync("https://example.test/a", false, cts.Token);
        await handler.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();
        Func<Task> run = () => task;
        await run.Should().ThrowAsync<OperationCanceledException>();
    }

    private sealed class WaitingHandler : HttpMessageHandler
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            return new();
        }
    }
}
