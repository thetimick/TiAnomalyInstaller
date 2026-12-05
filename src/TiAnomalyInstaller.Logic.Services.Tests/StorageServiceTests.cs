using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TiAnomalyInstaller.Logic.Services.IO;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Tests.Helpers;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public class StorageServiceTests
{
    [Fact]
    public void RecoveryCannotRestoreCleanStateAfterAnInterruptedInstallation()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        var policy = new InstallationPathPolicy(paths);
        Directory.CreateDirectory(paths.Storage);
        File.WriteAllText(paths.StorageFile + ".bak", "{\"Version\":\"1.0.0\",\"InstallationIncomplete\":false}");
        File.WriteAllText(paths.StorageFile, "unreadable after interrupted merge");
        using var sut = new StorageService(paths, policy, NullLogger<StorageService>.Instance,
            new AtomicFileWriter(new AtomicFileOperations(paths, policy), NullLogger<AtomicFileWriter>.Instance));
        sut.GetString(StorageServiceKey.Version).Should().Be("1.0.0");
        sut.GetBool(StorageServiceKey.InstallationIncomplete).Should().BeTrue();
    }
    [Fact]
    public void SuccessfulSnapshotCommitChangesBothKeysOnDisk()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        var policy = new InstallationPathPolicy(paths);
        var writer = new AtomicFileWriter(new AtomicFileOperations(paths, policy), NullLogger<AtomicFileWriter>.Instance);
        using var store = new StorageService(paths, policy, NullLogger<StorageService>.Instance, writer);
        store.ApplyAndSave(new Dictionary<StorageServiceKey, object?> {
            [StorageServiceKey.Version] = "2.0.0", [StorageServiceKey.ProfileUrl] = "https://example.test/config"
        });
        using var reloaded = new StorageService(paths, policy, NullLogger<StorageService>.Instance, writer);
        reloaded.GetString(StorageServiceKey.Version).Should().Be("2.0.0");
        reloaded.GetString(StorageServiceKey.ProfileUrl).Should().Be("https://example.test/config");
    }

    [Fact]
    public void DirtySnapshotCanBeSavedAfterWriterRecovers()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        var policy = new InstallationPathPolicy(paths);
        var actual = new AtomicFileWriter(new AtomicFileOperations(paths, policy), NullLogger<AtomicFileWriter>.Instance);
        var writer = Substitute.For<IAtomicFileWriter>();
        var fails = true;
        writer.When(w => w.Write(Arg.Any<string>(), Arg.Any<string>())).Do(call => {
            if (fails) throw new IOException("disk");
            actual.Write(call.ArgAt<string>(0), call.ArgAt<string>(1));
        });
        using var store = new StorageService(paths, policy, NullLogger<StorageService>.Instance, writer);
        store.Set(StorageServiceKey.Version, "2.0.0");
        Action save = store.Save;
        save.Should().Throw<IOException>();
        fails = false;
        save.Should().NotThrow();
        using var reloaded = new StorageService(paths, policy, NullLogger<StorageService>.Instance, actual);
        reloaded.GetString(StorageServiceKey.Version).Should().Be("2.0.0");
    }
    [Fact]
    public void RecoveryAndNextSaveKeepPreviousValidBackup()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        var policy = new InstallationPathPolicy(paths);
        Directory.CreateDirectory(paths.Storage);
        const string backup = "{\"Version\":\"1.0.0\"}";
        File.WriteAllText(paths.StorageFile, "broken");
        File.WriteAllText(paths.StorageFile + ".bak", backup);
        using var sut = new StorageService(paths, policy, NullLogger<StorageService>.Instance,
            new AtomicFileWriter(new AtomicFileOperations(paths, policy), NullLogger<AtomicFileWriter>.Instance));
        sut.GetString(StorageServiceKey.Version).Should().Be("1.0.0");
        sut.ApplyAndSave(new Dictionary<StorageServiceKey, object?> { [StorageServiceKey.Version] = "2.0.0" });
        File.ReadAllText(paths.StorageFile + ".bak").Should().Be(backup);
        Directory.GetFiles(paths.Storage, "*.corrupt-*").Select(File.ReadAllText).Should().Contain("broken");
    }
    [Fact]
    public void CorruptReloadDoesNotEraseMemoryOrOriginal()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        var policy = new InstallationPathPolicy(paths);
        Directory.CreateDirectory(paths.Storage);
        File.WriteAllText(paths.StorageFile, "{\"Version\":\"1.0.0\"}");
        using var sut = new StorageService(paths, policy, NullLogger<StorageService>.Instance,
            new AtomicFileWriter(new AtomicFileOperations(paths, policy), NullLogger<AtomicFileWriter>.Instance));
        File.WriteAllText(paths.StorageFile, "broken");
        File.WriteAllText(paths.StorageFile + ".bak", "also broken");
        Action reload = sut.Reload;
        reload.Should().Throw<InvalidDataException>();
        sut.GetString(StorageServiceKey.Version).Should().Be("1.0.0");
        File.ReadAllText(paths.StorageFile).Should().Be("broken");
        File.ReadAllText(paths.StorageFile + ".bak").Should().Be("also broken");
    }

    [Fact]
    public void FailedSnapshotCommitDoesNotPublishEitherKey()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        var writer = Substitute.For<IAtomicFileWriter>();
        using var sut = new StorageService(paths, new InstallationPathPolicy(paths), NullLogger<StorageService>.Instance, writer);
        sut.Set(StorageServiceKey.Version, "1.0.0");
        sut.Save();
        writer.When(w => w.Write(Arg.Any<string>(), Arg.Any<string>())).Do(_ => throw new IOException("disk"));
        Action apply = () => sut.ApplyAndSave(new Dictionary<StorageServiceKey, object?> {
            [StorageServiceKey.Version] = "2.0.0", [StorageServiceKey.ProfileUrl] = "new"
        });
        apply.Should().Throw<IOException>();
        sut.GetString(StorageServiceKey.Version).Should().Be("1.0.0");
        sut.GetString(StorageServiceKey.ProfileUrl).Should().BeNull();
    }
}
