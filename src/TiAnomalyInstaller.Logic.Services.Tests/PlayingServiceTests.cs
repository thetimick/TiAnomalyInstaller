using FluentAssertions;
using NSubstitute;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Processes;
using TiAnomalyInstaller.Logic.Services.Tests.Helpers;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public sealed class PlayingServiceTests
{
    [Fact]
    public async Task CancelledWaitKeepsProcessTrackedUntilItExits()
    {
        using var directory = new TemporaryDirectory();
        var paths = PrepareInstallation(directory.Path);
        var process = new FakeGameProcess();
        var launcher = Substitute.For<IProcessLauncher>();
        launcher.Start(paths.OrganizerExecutable, paths.Organizer).Returns(process);
        var service = new PlayingService(paths, new InstallationPathPolicy(paths), launcher);
        var states = new List<bool>();
        service.StateChanged += (_, _) => states.Add(service.IsRunning);
        using var cancellation = new CancellationTokenSource();

        var wait = service.PlayAsync(cancellation.Token);
        await cancellation.CancelAsync();
        Func<Task> cancelledWait = () => wait;
        await cancelledWait.Should().ThrowAsync<OperationCanceledException>();
        service.IsRunning.Should().BeTrue();
        process.IsDisposed.Should().BeFalse();
        await service.PlayAsync();
        launcher.Received(1).Start(paths.OrganizerExecutable, paths.Organizer);

        process.Exit();

        service.IsRunning.Should().BeFalse();
        process.IsDisposed.Should().BeTrue();
        process.HasExitSubscribers.Should().BeFalse();
        states.Should().Equal(true, false);
    }

    [Fact]
    public async Task DisposeAfterCancellationReleasesProcessHandleWithoutWaitingForExit()
    {
        using var directory = new TemporaryDirectory();
        var paths = PrepareInstallation(directory.Path);
        var process = new FakeGameProcess();
        var launcher = Substitute.For<IProcessLauncher>();
        launcher.Start(paths.OrganizerExecutable, paths.Organizer).Returns(process);
        var service = new PlayingService(paths, new InstallationPathPolicy(paths), launcher);
        using var cancellation = new CancellationTokenSource();

        var wait = service.PlayAsync(cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);

        Assert.IsAssignableFrom<IDisposable>(service).Dispose();

        Assert.False(process.HasExited);
        Assert.True(process.IsDisposed);
        Assert.False(process.HasExitSubscribers);
        Assert.False(service.IsRunning);
    }

    [Fact]
    public async Task ProcessWhichExitsBeforeSubscriptionIsDisposed()
    {
        using var directory = new TemporaryDirectory();
        var paths = PrepareInstallation(directory.Path);
        var process = new FakeGameProcess();
        process.Exit();
        var launcher = Substitute.For<IProcessLauncher>();
        launcher.Start(paths.OrganizerExecutable, paths.Organizer).Returns(process);
        var service = new PlayingService(paths, new InstallationPathPolicy(paths), launcher);

        await service.PlayAsync();

        service.IsRunning.Should().BeFalse();
        process.IsDisposed.Should().BeTrue();
        process.HasExitSubscribers.Should().BeFalse();
    }

    [Fact]
    public async Task CancelledPlayDoesNotStartProcess()
    {
        using var directory = new TemporaryDirectory();
        var paths = PrepareInstallation(directory.Path);
        var launcher = Substitute.For<IProcessLauncher>();
        var service = new PlayingService(paths, new InstallationPathPolicy(paths), launcher);

        var play = () => service.PlayAsync(new CancellationToken(canceled: true));

        await play.Should().ThrowAsync<OperationCanceledException>();
        launcher.DidNotReceive().Start(Arg.Any<string>(), Arg.Any<string>());
        service.IsRunning.Should().BeFalse();
    }

    private static InstallationPaths PrepareInstallation(string root)
    {
        var paths = new InstallationPaths(root);
        Directory.CreateDirectory(paths.Organizer);
        File.WriteAllText(paths.OrganizerExecutable, "test");
        return paths;
    }

    private sealed class FakeGameProcess : IGameProcess
    {
        private readonly TaskCompletionSource _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool HasExited => _exit.Task.IsCompleted;
        public bool IsDisposed { get; private set; }
        public bool HasExitSubscribers => Exited is not null;
        public event EventHandler? Exited;

        public Task WaitForExitAsync(CancellationToken token) => _exit.Task.WaitAsync(token);
        public void Dispose() => IsDisposed = true;

        public void Exit()
        {
            _exit.SetResult();
            Exited?.Invoke(this, EventArgs.Empty);
        }
    }
}
