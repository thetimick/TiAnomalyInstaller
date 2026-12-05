using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.Logic.Services.Entities;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Services.SevenZip;
using Microsoft.Extensions.DependencyInjection;
using TiAnomalyInstaller.Logic.Orchestrators.Planning;

namespace TiAnomalyInstaller.Logic.Orchestrators.Tests;

public sealed class ArchivePreparationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TiAnomaly-tests", Guid.NewGuid().ToString("N"));
    private readonly IStorageService _store = Substitute.For<IStorageService>();
    private readonly IConfigService _config = Substitute.For<IConfigService>();
    private readonly IHashCheckerService _hash = Substitute.For<IHashCheckerService>();
    private readonly ISevenZipService _extractor = Substitute.For<ISevenZipService>();
    private readonly ITransferService _transfer = Substitute.For<ITransferService>();
    private readonly IDownloaderService _download = Substitute.For<IDownloaderService>();
    private readonly IOrganizerService _organizer = Substitute.For<IOrganizerService>();
    private readonly IServiceProvider _provider = Substitute.For<IServiceProvider>();
    private readonly IInstallationPaths _paths;

    public ArchivePreparationTests()
    {
        Directory.CreateDirectory(_root);
        _paths = new InstallationPaths(_root);
        Directory.CreateDirectory(_paths.Downloads);
        _provider.GetService(typeof(IDownloaderService)).Returns(_download);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(_provider);
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        scopeFactory.CreateScope().Returns(scope);
        _provider.GetService(typeof(IServiceScopeFactory)).Returns(scopeFactory);
        _store.GetString(StorageServiceKey.ProfileUrl).Returns("https://example.test/config.yml");
        _store.GetString(StorageServiceKey.Version).Returns("1.0.0");
        _download.DownloadFileAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => File.WriteAllTextAsync(call.ArgAt<string>(1), "download", call.ArgAt<CancellationToken>(2)));
        _extractor.ToFolderAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IProgress<byte>>(), Arg.Any<CancellationToken>())
            .Returns(call => { Directory.CreateDirectory(call.ArgAt<string>(1)); return Task.CompletedTask; });
        _organizer.ConfigureAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(_ => {
            Directory.CreateDirectory(_paths.Vanilla);
            Directory.CreateDirectory(_paths.Organizer);
            File.WriteAllText(_paths.OrganizerExecutable, "fixture");
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task FreshDownloadMustMatchChecksum()
    {
        var sut = Create(Archive("Vanilla.7z"));
        Func<Task> install = () => sut.StartAsync();
        await install.Should().ThrowAsync<InvalidDataException>();
        await _extractor.DidNotReceiveWithAnyArgs().ToFolderAsync(default!, default!, default!, default);
        await _transfer.DidNotReceiveWithAnyArgs().MoveDirectory(default!, default!, default);
        _store.DidNotReceive().Set(StorageServiceKey.Version, "2.0.0");
        File.Exists(Path.Combine(_paths.Downloads, "Vanilla.7z")).Should().BeFalse();
    }

    [Fact]
    public async Task VerifiedCacheSkipsDownload()
    {
        File.WriteAllText(Path.Combine(_paths.Downloads, "Vanilla.7z"), "cached");
        _hash.OnFileAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        await Create(Archive("Vanilla.7z")).StartAsync();
        await _download.DidNotReceiveWithAnyArgs().DownloadFileAsync(default!, default!, default);
        await _extractor.Received(1).ToFolderAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IProgress<byte>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CorruptCacheIsReplacedAndRechecked()
    {
        var path = Path.Combine(_paths.Downloads, "Vanilla.7z");
        File.WriteAllText(path, "corrupt");
        _hash.OnFileAsync(path, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false, true);
        await Create(Archive("Vanilla.7z")).StartAsync();
        File.ReadAllText(path).Should().Be("download");
        await _hash.Received(2).OnFileAsync(path, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EqualStemsUseDifferentStaging()
    {
        _hash.OnFileAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        await Create(Archive("Vanilla.zip"), Archive("Vanilla.7z")).StartAsync();
        var destinations = _extractor.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(ISevenZipService.ToFolderAsync))
            .Select(c => (string)c.GetArguments()[1]!).ToList();
        destinations.Should().HaveCount(2).And.OnlyHaveUniqueItems();
        destinations.Should().OnlyContain(p => p.StartsWith(_paths.Staging + Path.DirectorySeparatorChar));
        destinations.Should().OnlyContain(p => !Directory.Exists(p));
    }

    [Fact]
    public async Task DuplicateDownloadNamesAreRejected()
    {
        Func<Task> install = () => Create(Archive("Vanilla.7z"), Archive("vanilla.7z")).StartAsync();
        await install.Should().ThrowAsync<InvalidDataException>();
        await _download.DidNotReceiveWithAnyArgs().DownloadFileAsync(default!, default!, default);
    }

    [Fact]
    public async Task AllChecksumsAreVerifiedBeforeAnyExtraction()
    {
        var badCheck = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _hash.OnFileAsync(Arg.Is<string>(p => p.EndsWith("good.7z")), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        _hash.OnFileAsync(Arg.Is<string>(p => p.EndsWith("bad.7z")), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(badCheck.Task);
        var run = Create(Archive("good.7z"), Archive("bad.7z")).StartAsync();
        await Task.Yield();
        await _extractor.DidNotReceiveWithAnyArgs().ToFolderAsync(default!, default!, default!, default);
        badCheck.SetResult(false);
        Func<Task> install = () => run;
        await install.Should().ThrowAsync<InvalidDataException>();
        await _extractor.DidNotReceiveWithAnyArgs().ToFolderAsync(default!, default!, default!, default);
    }

    private InstallOrchestrator Create(params RemoteConfigEntity.ArchiveItemEntity[] archives)
    {
        var config = new RemoteConfigEntity {
            SchemaVersion = "1.0",
            Metadata = new() { Title = "Test", Profile = "Default", LatestVersion = "2.0.0" },
            Visual = new(), Size = new(), Archives = new() { Install = archives.ToList() }
        };
        _config.ObtainRemoteConfigAsync(Arg.Any<string>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(config);
        return new(_store, _config, _hash, _extractor, _organizer, _transfer,
            NullLogger<InstallOrchestrator>.Instance, _provider, _paths, new InstallationPathPolicy(_paths),
            new InstallationPlanner(), new InstallationStateReader(_paths, new InstallationPathPolicy(_paths), _store),
            new RequiredSpaceEstimator(), new DiskSpaceProvider());
    }

    private static RemoteConfigEntity.ArchiveItemEntity Archive(string name) => new() {
        FileName = name, Url = "https://example.test/" + name, ExtractToFolder = "Vanilla", Version = "2.0.0",
        Checksum = new() { Value = "0123456789ABCDEF0123456789ABCDEF" }
    };

    public void Dispose() => Directory.Delete(_root, true);
}
