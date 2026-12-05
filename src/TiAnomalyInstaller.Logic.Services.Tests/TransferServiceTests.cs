using FluentAssertions;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Tests.Helpers;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public class TransferServiceTests
{
    [Fact]
    public async Task CancellationAtSecondFileCheckLeavesSecondFileUnmoved()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        var source = Path.Combine(paths.Staging, "run");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "a.txt"), "a");
        File.WriteAllText(Path.Combine(source, "b.txt"), "b");
        using var cts = new CancellationTokenSource();
        var checkedFiles = 0;
        var policy = new CallbackPolicy(new InstallationPathPolicy(paths), path => {
            if (path.StartsWith(paths.Vanilla, StringComparison.OrdinalIgnoreCase) && path.EndsWith(".txt") && ++checkedFiles == 2)
                cts.Cancel();
        });
        Func<Task> move = () => new TransferService(paths, policy).MoveDirectory(source, paths.Vanilla, cts.Token);
        await move.Should().ThrowAsync<OperationCanceledException>();
        Directory.GetFiles(source).Should().HaveCount(1);
        Directory.GetFiles(paths.Vanilla).Should().HaveCount(1);
    }
    [Fact]
    public async Task PreCancelledMoveDoesNotTouchFiles()
    {
        using var temp = new TemporaryDirectory();
        var paths = new InstallationPaths(temp.Path);
        var source = Path.Combine(paths.Staging, "run");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "a"), "original");
        var service = new TransferService(paths, new InstallationPathPolicy(paths));
        Func<Task> move = () => service.MoveDirectory(source, paths.Vanilla, new CancellationToken(true));
        await move.Should().ThrowAsync<OperationCanceledException>();
        File.ReadAllText(Path.Combine(source, "a")).Should().Be("original");
        Directory.Exists(paths.Vanilla).Should().BeFalse();
    }

    [Fact]
    public async Task MoveFailureRetainsSource()
    {
        using var temp = new TemporaryDirectory();
        var paths = new InstallationPaths(temp.Path);
        var source = Path.Combine(paths.Staging, "run");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(Path.Combine(paths.Vanilla, "a"));
        File.WriteAllText(Path.Combine(source, "a"), "original");
        var service = new TransferService(paths, new InstallationPathPolicy(paths));
        Func<Task> move = () => service.MoveDirectory(source, paths.Vanilla, default);
        var error = await move.Should().ThrowAsync<Exception>();
        error.Which.Should().Match<Exception>(ex => ex is IOException || ex is UnauthorizedAccessException);
        File.ReadAllText(Path.Combine(source, "a")).Should().Be("original");
    }

    private sealed class CallbackPolicy(IInstallationPathPolicy inner, Action<string> onCheck) : IInstallationPathPolicy
    {
        public string ResolveArchiveFile(string name) => inner.ResolveArchiveFile(name);
        public string ResolveDestination(string relative) => inner.ResolveDestination(relative);
        public void EnsureContained(string root, string path) { inner.EnsureContained(root, path); onCheck(path); }
    }
}


