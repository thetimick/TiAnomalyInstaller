using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TiAnomalyInstaller.Logic.Services.IO;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Services;
using TiAnomalyInstaller.Logic.Services.Tests.Helpers;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public sealed class CleanupServiceTests
{
    [Fact]
    public async Task UnsafeOrganizerPathLeavesVanillaIntact()
    {
        using var root = new TemporaryDirectory();
        using var outsideDirectory = new TemporaryDirectory();
        var paths = Substitute.For<IInstallationPaths>();
        paths.Root.Returns(root.Path);
        paths.Vanilla.Returns(Directory.CreateDirectory(Path.Combine(root.Path, "Vanilla")).FullName);
        paths.Organizer.Returns(outsideDirectory.Path);
        var storage = Substitute.For<IStorageService>();
        var cleanup = new CleanupService(storage, paths, new InstallationPathPolicy(paths));

        var delete = () => cleanup.RemoveGameAsync(CancellationToken.None);

        await delete.Should().ThrowAsync<ArgumentException>();
        Directory.Exists(paths.Vanilla).Should().BeTrue();
        Directory.Exists(outsideDirectory.Path).Should().BeTrue();
        storage.DidNotReceive().ApplyAndSave(Arg.Any<IReadOnlyDictionary<StorageServiceKey, object?>>());
    }

    [Fact]
    public async Task CancelledCleanupLeavesGameAndVersionIntact()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        Directory.CreateDirectory(paths.Vanilla);
        Directory.CreateDirectory(paths.Organizer);
        var storage = Substitute.For<IStorageService>();
        var cleanup = new CleanupService(storage, paths, new InstallationPathPolicy(paths));

        var delete = () => cleanup.RemoveGameAsync(new CancellationToken(canceled: true));

        await delete.Should().ThrowAsync<OperationCanceledException>();
        Directory.Exists(paths.Vanilla).Should().BeTrue();
        Directory.Exists(paths.Organizer).Should().BeTrue();
        storage.DidNotReceive().ApplyAndSave(Arg.Any<IReadOnlyDictionary<StorageServiceKey, object?>>());
    }

    [Fact]
    public async Task CancellationAtFileBoundaryLeavesFileIntact()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        Directory.CreateDirectory(paths.Vanilla);
        var file = Path.Combine(paths.Vanilla, "game.txt");
        File.WriteAllText(file, "test");
        using var cancellation = new CancellationTokenSource();
        var policy = Substitute.For<IInstallationPathPolicy>();
        var realPolicy = new InstallationPathPolicy(paths);
        policy.When(x => x.EnsureContained(paths.Root, Arg.Any<string>())).Do(call =>
        {
            var path = call.ArgAt<string>(1);
            realPolicy.EnsureContained(paths.Root, path);
            if (path == file)
                cancellation.Cancel();
        });
        var storage = Substitute.For<IStorageService>();
        var cleanup = new CleanupService(storage, paths, policy);

        var delete = () => cleanup.RemoveGameAsync(cancellation.Token);

        await delete.Should().ThrowAsync<OperationCanceledException>();
        File.Exists(file).Should().BeTrue();
        storage.Received(1).ApplyAndSave(Arg.Is<IReadOnlyDictionary<StorageServiceKey, object?>>(changes =>
            changes.Count == 1 && Equals(changes[StorageServiceKey.InstallationIncomplete], true)));
    }

    [Fact]
    public async Task PartialGameDeletionPersistsIncompleteInstallation()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        Directory.CreateDirectory(paths.Vanilla);
        File.WriteAllText(Path.Combine(paths.Vanilla, "game.txt"), "test");
        Directory.CreateDirectory(paths.Organizer);
        File.WriteAllText(paths.OrganizerExecutable, "test");
        var realPolicy = new InstallationPathPolicy(paths);
        var policy = Substitute.For<IInstallationPathPolicy>();
        policy.When(x => x.EnsureContained(paths.Root, Arg.Any<string>())).Do(call =>
        {
            var path = call.ArgAt<string>(1);
            realPolicy.EnsureContained(paths.Root, path);
            if (path == paths.OrganizerExecutable)
                throw new IOException("Unable to remove the organizer executable.");
        });
        var writer = new AtomicFileWriter(new AtomicFileOperations(paths, realPolicy), NullLogger<AtomicFileWriter>.Instance);
        using var storage = new StorageService(paths, realPolicy, NullLogger<StorageService>.Instance, writer);
        storage.ApplyAndSave(new Dictionary<StorageServiceKey, object?> { [StorageServiceKey.Version] = "1.0" });
        var cleanup = new CleanupService(storage, paths, policy);

        var delete = () => cleanup.RemoveGameAsync(CancellationToken.None);

        await delete.Should().ThrowAsync<IOException>();
        Directory.Exists(paths.Vanilla).Should().BeFalse();
        File.Exists(paths.OrganizerExecutable).Should().BeTrue();
        storage.GetBool(StorageServiceKey.InstallationIncomplete).Should().BeTrue();
        using var reloaded = new StorageService(paths, realPolicy, NullLogger<StorageService>.Instance, writer);
        reloaded.GetBool(StorageServiceKey.InstallationIncomplete).Should().BeTrue();
        reloaded.GetString(StorageServiceKey.Version).Should().Be("1.0");
    }

    [Fact]
    public async Task RemovesArchivesAndStagingWithoutDeletingGame()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        var nestedArchive = Directory.CreateDirectory(Path.Combine(paths.Downloads, "nested"));
        File.WriteAllText(Path.Combine(nestedArchive.FullName, "archive.7z"), "test");
        Directory.CreateDirectory(paths.Staging);
        Directory.CreateDirectory(paths.Vanilla);
        var storage = Substitute.For<IStorageService>();
        var cleanup = new CleanupService(storage, paths, new InstallationPathPolicy(paths));

        await cleanup.RemoveArchivesAsync(CancellationToken.None);

        Directory.Exists(paths.Downloads).Should().BeFalse();
        Directory.Exists(paths.Staging).Should().BeFalse();
        Directory.Exists(paths.Vanilla).Should().BeTrue();
        storage.DidNotReceive().ApplyAndSave(Arg.Any<IReadOnlyDictionary<StorageServiceKey, object?>>());
    }
}
