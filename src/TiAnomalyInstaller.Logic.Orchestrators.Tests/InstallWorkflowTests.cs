using System.IO.Compression;
using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RichardSzalay.MockHttp;
using TiAnomalyInstaller.Logic.Orchestrators.Planning;
using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.Logic.Services.Entities;
using TiAnomalyInstaller.Logic.Services.IO;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Services.SevenZip;
using TiAnomalyInstaller.Logic.Services.Validation;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TiAnomalyInstaller.Logic.Orchestrators.Tests;

public class InstallWorkflowTests
{
    [Theory]
    [InlineData(512, false, true)]
    [InlineData(299, false, false)]
    [InlineData(299, true, true)]
    public async Task RealPreflightUsesSelectedPatchAndVerifiedCache(int availableMiB, bool cached, bool succeeds)
    {
        using var fixture = new Fixture();
        fixture.Seed("1.0.0", true);
        fixture.UseSchema11PatchSizes();
        fixture.AvailableBytes = availableMiB * 1048576L;
        if (cached) fixture.CacheAll();
        Func<Task> install = () => fixture.Create().StartAsync();
        if (succeeds)
        {
            await install();
            fixture.Store.GetString(StorageServiceKey.Version).Should().Be("1.2.0");
        }
        else
        {
            await install.Should().ThrowAsync<InstallOrchestrator.FreeSpaceIsNotAvailableException>();
            fixture.DownloadCount.Should().Be(0);
            fixture.Store.GetString(StorageServiceKey.Version).Should().Be("1.0.0");
            fixture.Store.GetBool(StorageServiceKey.InstallationIncomplete).Should().BeFalse();
        }
        fixture.DiskChecks.Should().Be(1);
    }

    [Fact]
    public async Task NoOpDoesNotCheckDiskOrDownload()
    {
        using var fixture = new Fixture();
        fixture.Seed("1.2.0", true);
        fixture.AvailableBytes = 0;
        await fixture.Create().StartAsync();
        fixture.DiskChecks.Should().Be(0);
        fixture.DownloadCount.Should().Be(0);
    }
    [Fact]
    public async Task VerifiedButIncompleteBaseCannotPublishSuccessfulVersion()
    {
        using var fixture = new Fixture(omitExecutable: true);
        Func<Task> install = () => fixture.Create().StartAsync();
        await install.Should().ThrowAsync<InvalidDataException>();
        fixture.Store.GetString(StorageServiceKey.Version).Should().BeNull();
        fixture.Store.GetBool(StorageServiceKey.InstallationIncomplete).Should().BeTrue();
    }
    [Theory]
    [InlineData("clean")]
    [InlineData("update")]
    [InlineData("repair")]
    [InlineData("cache")]
    public async Task InstallUpdateRepairAndCachePublishVersionAfterSuccess(string mode)
    {
        using var fixture = new Fixture();
        if (mode is "update" or "repair") fixture.Seed(mode == "update" ? "1.0.0" : "1.2.0", mode == "update");
        if (mode == "cache") fixture.CacheAll();
        await fixture.Create().StartAsync();
        fixture.Store.GetString(StorageServiceKey.Version).Should().Be("1.2.0");
        fixture.Store.GetBool(StorageServiceKey.InstallationIncomplete).Should().BeFalse();
        File.ReadAllText(Path.Combine(fixture.Paths.Vanilla, "patched.txt")).Should().Be("patched");
        if (mode == "cache") fixture.DownloadCount.Should().Be(0);
        if (mode == "update") fixture.DownloadCount.Should().Be(1);
        File.ReadAllText(fixture.Paths.OrganizerConfig).Should().Contain(mode is "update" or "repair"
            ? "selected_profile=User profile" : "selected_profile=@ByteArray(User profile)");
        fixture.AssertSentinel();
    }

    [Theory]
    [InlineData("merge")]
    [InlineData("final-save")]
    public async Task FailureRetainsPreviousVersionAndMarkerForRepair(string failure)
    {
        using var fixture = new Fixture();
        fixture.Seed("0.9.0", true);
        var transfer = new FailingTransfer(new TransferService(fixture.Paths, fixture.Policy), failure == "merge" ? 2 : int.MaxValue);
        if (failure == "final-save") fixture.Writer.FailOnWrite = fixture.Writer.Writes + 2;
        Func<Task> install = () => fixture.Create(transfer).StartAsync();
        await install.Should().ThrowAsync<IOException>();
        fixture.Store.GetString(StorageServiceKey.Version).Should().Be("0.9.0");
        fixture.Store.GetBool(StorageServiceKey.InstallationIncomplete).Should().BeTrue();
        using var reloaded = fixture.NewStore();
        reloaded.GetString(StorageServiceKey.Version).Should().Be("0.9.0");
        reloaded.GetBool(StorageServiceKey.InstallationIncomplete).Should().BeTrue();
        new InstallationPlanner().Build(fixture.Config, fixture.Reader.Read()).Mode.Should().Be(InstallationMode.Repair);
        fixture.AssertSentinel();
    }

    [Theory]
    [InlineData("download")]
    [InlineData("extract")]
    [InlineData("merge")]
    [InlineData("configure")]
    public async Task CancellationAtEachBoundaryDoesNotPublishSuccess(string boundary)
    {
        using var fixture = new Fixture();
        fixture.Seed("0.9.0", true);
        using var cts = new CancellationTokenSource();
        fixture.CancelAt = boundary;
        fixture.Cancellation = cts;
        Func<Task> install = () => fixture.Create().StartAsync(cts.Token);
        await install.Should().ThrowAsync<OperationCanceledException>();
        fixture.Store.GetString(StorageServiceKey.Version).Should().Be("0.9.0");
        fixture.Store.GetBool(StorageServiceKey.InstallationIncomplete).Should().Be(boundary is "merge" or "configure");
        if (Directory.Exists(fixture.Paths.Staging)) Directory.GetDirectories(fixture.Paths.Staging).Should().BeEmpty();
        fixture.AssertSentinel();
    }

    [Fact]
    public async Task MismatchNeverTouchesInstallation()
    {
        using var fixture = new Fixture();
        fixture.CorruptDownload = true;
        Func<Task> install = () => fixture.Create().StartAsync();
        await install.Should().ThrowAsync<InvalidDataException>();
        Directory.Exists(fixture.Paths.Vanilla).Should().BeFalse();
        fixture.Store.GetString(StorageServiceKey.Version).Should().BeNull();
        fixture.AssertSentinel();
    }

    [Fact]
    public async Task InvalidProfileNeverStartsDownloadsOrChangesVersion()
    {
        using var fixture = new Fixture(invalidProfile: true);
        Func<Task> install = () => fixture.Create().StartAsync();
        await install.Should().ThrowAsync<InvalidDataException>();
        fixture.DownloadCount.Should().Be(0);
        Directory.Exists(fixture.Paths.Vanilla).Should().BeFalse();
        fixture.Store.GetString(StorageServiceKey.Version).Should().BeNull();
        fixture.AssertSentinel();
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _directory = Directory.CreateTempSubdirectory("TiAnomalyWorkflow-").FullName;
        private readonly Dictionary<string, byte[]> _downloads = new();
        private readonly MockHttpMessageHandler _http = new();
        private readonly IServiceProvider _provider;
        public IInstallationPaths Paths { get; }
        public IInstallationPathPolicy Policy { get; }
        public StorageService Store { get; }
        public CountingWriter Writer { get; }
        public InstallationStateReader Reader { get; }
        public RemoteConfigEntity Config { get; private set; }
        public long AvailableBytes = long.MaxValue;
        public int DiskChecks;
        public int DownloadCount;
        public bool CorruptDownload;
        public string? CancelAt;
        public CancellationTokenSource? Cancellation;

        public Fixture(bool omitExecutable = false, bool invalidProfile = false)
        {
            Paths = new InstallationPaths(Path.Combine(_directory, "install"));
            Directory.CreateDirectory(Paths.Root);
            File.WriteAllText(Path.Combine(_directory, "sentinel"), "outside unchanged");
            Policy = new InstallationPathPolicy(Paths);
            Writer = new(new AtomicFileWriter(new AtomicFileOperations(Paths, Policy), NullLogger<AtomicFileWriter>.Instance));
            Store = NewStore();
            Store.ApplyAndSave(new Dictionary<StorageServiceKey, object?> { [StorageServiceKey.ProfileUrl] = "https://example.test/config" });
            Reader = new(Paths, Policy, Store);
            var vanilla = Archive("vanilla.zip", "Vanilla", new() { ["base.txt"] = "base" });
            var organizerFiles = new Dictionary<string, string> { ["ModOrganizer.ini"] = "[General]\nselected_profile=Archive default\n" };
            if (!omitExecutable) organizerFiles["ModOrganizer.exe"] = "fake exe";
            var organizer = Archive("organizer.zip", "Organizer", organizerFiles);
            var patch = Archive("patch.zip", "Vanilla", new() { ["patched.txt"] = "patched" }) with {
                Version = null, Patch = new() { FromVersion = "1.0.0", ToVersion = "1.2.0" }
            };
            Config = new() { SchemaVersion = "1.0", Metadata = new() { Title = "Test", Profile = "User profile", LatestVersion = "1.2.0" },
                Visual = new(), Size = new(), Archives = new() { Install = [vanilla, organizer], Patch = [patch] } };
            if (invalidProfile) Config = Config with { SchemaVersion = "unsupported" };
            _http.When("https://example.test/config").Respond(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK) {
                Content = new StringContent(new SerializerBuilder().WithNamingConvention(UnderscoredNamingConvention.Instance).Build().Serialize(Config))
            });
            var downloader = Substitute.For<IDownloaderService>();
            downloader.DownloadFileAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(async call => {
                Interlocked.Increment(ref DownloadCount);
                StopAt("download");
                var token = call.ArgAt<CancellationToken>(2);
                token.ThrowIfCancellationRequested();
                Directory.CreateDirectory(Paths.Downloads);
                await File.WriteAllBytesAsync(call.ArgAt<string>(1), CorruptDownload ? [1, 2, 3] : _downloads[call.ArgAt<string>(0)], token);
            });
            _provider = Substitute.For<IServiceProvider>();
            _provider.GetService(typeof(IDownloaderService)).Returns(downloader);
            var scope = Substitute.For<IServiceScope>();
            scope.ServiceProvider.Returns(_provider);
            var scopes = Substitute.For<IServiceScopeFactory>();
            scopes.CreateScope().Returns(scope);
            _provider.GetService(typeof(IServiceScopeFactory)).Returns(scopes);
        }

        public StorageService NewStore() => new(Paths, Policy, NullLogger<StorageService>.Instance, Writer);

        public void Seed(string version, bool executable)
        {
            Directory.CreateDirectory(Paths.Vanilla);
            Directory.CreateDirectory(Paths.Organizer);
            if (executable) File.WriteAllText(Paths.OrganizerExecutable, "fake exe");
            File.WriteAllText(Paths.OrganizerConfig, "[General]\nselected_profile=User profile\n[customExecutables]\nsize=1\n1\\title=Custom\n1\\binary=C:/user/tool.exe\n");
            Store.ApplyAndSave(new Dictionary<StorageServiceKey, object?> { [StorageServiceKey.Version] = version });
        }

        public void CacheAll()
        {
            Directory.CreateDirectory(Paths.Downloads);
            foreach (var archive in Config.Archives.Install.Concat(Config.Archives.Patch))
                File.WriteAllBytes(Policy.ResolveArchiveFile(archive.FileName), _downloads[archive.Url]);
        }

        public void UseSchema11PatchSizes()
        {
            Config = Config with {
                SchemaVersion = "1.1", Metadata = Config.Metadata with { BaseVersion = "1.0.0" },
                Archives = new() {
                    Install = Config.Archives.Install.Select(a => a with { DownloadBytes = 100, UnpackedBytes = 200 }).ToList(),
                    Patch = Config.Archives.Patch.Select(a => a with { DownloadBytes = 104857600, UnpackedBytes = 209715200 }).ToList()
                }
            };
        }

        public InstallOrchestrator Create(ITransferService? transfer = null)
        {
            var configService = new ConfigService(_http.ToHttpClient(), NullLogger<ConfigService>.Instance, new RemoteConfigValidator(Policy));
            var extractor = Substitute.For<ISevenZipService>();
            extractor.ToFolderAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IProgress<byte>>(), Arg.Any<CancellationToken>()).Returns(call => {
                StopAt("extract");
                call.ArgAt<CancellationToken>(3).ThrowIfCancellationRequested();
                ZipFile.ExtractToDirectory(call.ArgAt<string>(0), call.ArgAt<string>(1));
                return Task.CompletedTask;
            });
            var organizer = Substitute.For<IOrganizerService>();
            organizer.ConfigureAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(async call => {
                StopAt("configure");
                await new OrganizerService(Paths, Policy, Writer).ConfigureAsync(call.ArgAt<string>(0), call.ArgAt<CancellationToken>(1));
            });
            var actualTransfer = transfer ?? new TransferService(Paths, Policy);
            var boundaryTransfer = Substitute.For<ITransferService>();
            boundaryTransfer.MoveDirectory(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call => {
                StopAt("merge");
                return actualTransfer.MoveDirectory(call.ArgAt<string>(0), call.ArgAt<string>(1), call.ArgAt<CancellationToken>(2));
            });
            var disk = Substitute.For<IDiskSpaceProvider>();
            disk.GetAvailableBytes(Arg.Any<string>()).Returns(_ => { ++DiskChecks; return AvailableBytes; });
            return new(Store, configService, new HashCheckerService(NullLogger<HashCheckerService>.Instance), extractor, organizer, boundaryTransfer,
                NullLogger<InstallOrchestrator>.Instance, _provider, Paths, Policy, new InstallationPlanner(), Reader,
                new RequiredSpaceEstimator(), disk);
        }

        public void AssertSentinel() => File.ReadAllText(Path.Combine(_directory, "sentinel")).Should().Be("outside unchanged");
        private void StopAt(string boundary) { if (CancelAt == boundary) Cancellation!.Cancel(); }

        private RemoteConfigEntity.ArchiveItemEntity Archive(string name, string destination, Dictionary<string, string> files)
        {
            using var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
                foreach (var pair in files)
                {
                    using var writer = new StreamWriter(zip.CreateEntry(pair.Key).Open());
                    writer.Write(pair.Value);
                }
            var bytes = stream.ToArray();
            var url = "https://example.test/" + name;
            _downloads[url] = bytes;
            return new() { FileName = name, Url = url, ExtractToFolder = destination, Version = "1.0.0",
                Checksum = new() { Value = Convert.ToHexString(MD5.HashData(bytes)) } };
        }

        public void Dispose() { Store.Dispose(); _http.Dispose(); Directory.Delete(_directory, true); }
    }

    private sealed class FailingTransfer(ITransferService inner, int failOn) : ITransferService
    {
        private int _calls;
        public Task MoveDirectory(string source, string destination, CancellationToken token) => ++_calls == failOn
            ? Task.FromException(new IOException("merge failed")) : inner.MoveDirectory(source, destination, token);
    }

    private sealed class CountingWriter(IAtomicFileWriter inner) : IAtomicFileWriter
    {
        public int Writes;
        public int FailOnWrite = int.MaxValue;
        public void Write(string path, string content)
        {
            if (++Writes == FailOnWrite) throw new IOException("commit failed");
            inner.Write(path, content);
        }
        public Task WriteAsync(string path, string content, CancellationToken token) => inner.WriteAsync(path, content, token);
    }
}
