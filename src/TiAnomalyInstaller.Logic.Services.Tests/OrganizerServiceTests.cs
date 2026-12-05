using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using TiAnomalyInstaller.Logic.Services.IO;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Tests.Helpers;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public class OrganizerServiceTests
{
    [Fact]
    public async Task ReorderedKnownExecutablesUseTheirTitlesAndUnknownTitlesRemainUntouched()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        var policy = new InstallationPathPolicy(paths);
        Directory.CreateDirectory(paths.Organizer);
        File.WriteAllText(paths.OrganizerConfig, "[General]\nselected_profile=Custom\n[customExecutables]\nsize=2\n1\\title=Anomaly (My tool)\n1\\binary=C:/custom.exe\n2\\title=Anomaly Launcher\n2\\binary=old\n");
        var writer = new AtomicFileWriter(new AtomicFileOperations(paths, policy), NullLogger<AtomicFileWriter>.Instance);
        await new OrganizerService(paths, policy, writer).ConfigureAsync("Default", default);
        var content = File.ReadAllText(paths.OrganizerConfig);
        content.Should().Contain("1\\binary=C:/custom.exe").And.Contain("2\\binary=" + paths.Vanilla.Replace('\\', '/') + "/AnomalyLauncher.exe")
            .And.Contain("2\\workingDirectory=" + paths.Vanilla.Replace('\\', '/'));
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExistingConfigPreservesUserSettingsAndCancellation(bool cancelled)
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        var policy = new InstallationPathPolicy(paths);
        Directory.CreateDirectory(paths.Organizer);
        const string original = "; comment\r\n[General]\r\nselected_profile=My profile\r\ngamePath=old\r\n[customExecutables]\r\nsize=1\r\n1\\title=Custom tool\r\n1\\binary=C:/user/tool.exe\r\n[custom]\r\nvalue=keep\r\n";
        File.WriteAllText(paths.OrganizerConfig, original);
        var writer = new AtomicFileWriter(new AtomicFileOperations(paths, policy), NullLogger<AtomicFileWriter>.Instance);
        var sut = new OrganizerService(paths, policy, writer);
        if (cancelled)
        {
            Func<Task> configure = () => sut.ConfigureAsync("Default", new CancellationToken(true));
            await configure.Should().ThrowAsync<OperationCanceledException>();
            File.ReadAllText(paths.OrganizerConfig).Should().Be(original);
        }
        else
        {
            await sut.ConfigureAsync("Default", default);
            var actual = File.ReadAllText(paths.OrganizerConfig);
            actual.Should().Contain("; comment").And.Contain("selected_profile=My profile").And.Contain("1\\binary=C:/user/tool.exe")
                .And.Contain("[custom]\r\nvalue=keep").And.Contain("gamePath=@ByteArray(");
        }
    }
}
