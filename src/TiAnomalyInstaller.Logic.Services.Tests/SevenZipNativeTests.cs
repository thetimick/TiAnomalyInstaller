using System.IO.Compression;
using FluentAssertions;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Services.SevenZip;
using TiAnomalyInstaller.Logic.Services.Tests.Helpers;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public class SevenZipNativeTests
{
    [Theory]
    [InlineData("safe.txt", false)]
    [InlineData("../outside.txt", true)]
    public async Task NativeAdapterExtractsLocalZipAndRejectsTraversal(string entry, bool unsafeEntry)
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        Directory.CreateDirectory(paths.Downloads);
        var archive = Path.Combine(paths.Downloads, "tiny.zip");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(zip.CreateEntry(entry).Open());
            writer.Write("local fixture");
        }
        var destination = Path.Combine(paths.Staging, "run");
        var service = new SevenZipService(new SharpSevenZipExtractorFactory(), paths, new InstallationPathPolicy(paths));
        Func<Task> extract = () => service.ToFolderAsync(archive, destination, new Progress<byte>(), default);
        if (unsafeEntry)
        {
            await extract.Should().ThrowAsync<InvalidDataException>();
            File.Exists(Path.Combine(paths.Staging, "outside.txt")).Should().BeFalse();
        }
        else
        {
            await extract();
            File.ReadAllText(Path.Combine(destination, "safe.txt")).Should().Be("local fixture");
        }
    }
}
