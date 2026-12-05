using FluentAssertions;
using NSubstitute;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Services.SevenZip;
using TiAnomalyInstaller.Logic.Services.Tests.Helpers;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public class SevenZipCancellationTests
{
    [Fact]
    public async Task CancellationDoesNotReleaseOperationWhileExtractorStillWrites()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        var factory = Substitute.For<ISharpSevenZipExtractorFactory>();
        using var cts = new CancellationTokenSource();
        var extractor = new HoldingExtractor(cts);
        factory.MakeExtractor(Arg.Any<string>()).Returns(extractor);
        var sut = new SevenZipService(factory, paths, new InstallationPathPolicy(paths));
        var operation = sut.ToFolderAsync(Path.Combine(paths.Downloads, "tiny.zip"), Path.Combine(paths.Staging, "run"), new Progress<byte>(), cts.Token);
        await extractor.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.IsCancellationRequested.Should().BeTrue();
        operation.IsCompleted.Should().BeFalse();
        extractor.Release.SetResult();
        Func<Task> wait = () => operation;
        await wait.Should().ThrowAsync<OperationCanceledException>();
        extractor.Finished.Should().BeTrue();
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationWaitsForExtractorAndThrows(bool beforeStart)
    {
        using var temp = new TemporaryDirectory();
        var paths = new InstallationPaths(temp.Path);
        var factory = Substitute.For<ISharpSevenZipExtractorFactory>();
        using var cts = new CancellationTokenSource();
        var extractor = new FakeExtractor(() => cts.Cancel());
        factory.MakeExtractor(Arg.Any<string>()).Returns(extractor);
        if (beforeStart) cts.Cancel();
        var service = new SevenZipService(factory, paths, new InstallationPathPolicy(paths));
        Func<Task> run = () => service.ToFolderAsync(Path.Combine(paths.Downloads, "a.7z"),
            Path.Combine(paths.Staging, "run"), new Progress<byte>(), cts.Token);
        await run.Should().ThrowAsync<OperationCanceledException>();
        extractor.Started.Should().Be(!beforeStart);
        if (!beforeStart) extractor.Finished.Should().BeTrue();
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("C:/outside")]
    [InlineData("safe/../../outside")]
    [InlineData("safe/file:stream")]
    public async Task UnsafeEntryIsStoppedBeforeWrite(string entry)
    {
        using var temp = new TemporaryDirectory();
        var paths = new InstallationPaths(temp.Path);
        var factory = Substitute.For<ISharpSevenZipExtractorFactory>();
        var extractor = new FakeExtractor(() => { }, entry);
        factory.MakeExtractor(Arg.Any<string>()).Returns(extractor);
        var service = new SevenZipService(factory, paths, new InstallationPathPolicy(paths));
        Func<Task> run = () => service.ToFolderAsync(Path.Combine(paths.Downloads, "a.7z"),
            Path.Combine(paths.Staging, "run"), new Progress<byte>(), default);
        await run.Should().ThrowAsync<InvalidDataException>();
        extractor.WroteEntry.Should().BeFalse();
    }

    private sealed class FakeExtractor(Action onProgress, string entry = "safe.txt") : IArchiveExtractor
    {
        public event EventHandler<ArchiveEntryStartedEventArgs>? FileStarted;
        public event EventHandler<byte>? ProgressChanged;
        public bool Started, Finished, WroteEntry;
        public Task ExtractAsync(string destination)
        {
            Started = true;
            onProgress();
            ProgressChanged?.Invoke(this, 1);
            var args = new ArchiveEntryStartedEventArgs(entry);
            FileStarted?.Invoke(this, args);
            WroteEntry = !args.Cancel;
            Finished = true;
            return Task.CompletedTask;
        }
        public void Dispose() { }
    }

    private sealed class HoldingExtractor(CancellationTokenSource cts) : IArchiveExtractor
    {
        public event EventHandler<ArchiveEntryStartedEventArgs>? FileStarted;
        public event EventHandler<byte>? ProgressChanged;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Finished;
        public async Task ExtractAsync(string destination)
        {
            FileStarted?.Invoke(this, new("a.txt"));
            cts.Cancel();
            ProgressChanged?.Invoke(this, 1);
            Started.SetResult();
            await Release.Task;
            Finished = true;
        }
        public void Dispose() { }
    }
}
