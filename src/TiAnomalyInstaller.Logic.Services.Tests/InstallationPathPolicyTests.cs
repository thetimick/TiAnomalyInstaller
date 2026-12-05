using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using FluentAssertions;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Tests.Helpers;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public class InstallationPathPolicyTests
{
    [Fact]
    public void ExistingWindowsShortAliasIsRejected()
    {
        using var root = new TemporaryDirectory();
        var paths = new InstallationPaths(root.Path);
        var policy = new InstallationPathPolicy(paths);
        Directory.CreateDirectory(paths.Organizer);
        File.WriteAllText(paths.OrganizerConfig, "user settings");
        var buffer = new StringBuilder(32768);
        Assert.NotEqual(0u, GetShortPathName(paths.OrganizerConfig, buffer, (uint)buffer.Capacity));
        var alias = Path.Combine(paths.Organizer, Path.GetFileName(buffer.ToString()));
        Assert.False(alias.Equals(paths.OrganizerConfig, StringComparison.OrdinalIgnoreCase), "The temp volume must provide the 8.3 fixture alias.");
        Action resolve = () => policy.EnsureContained(paths.Organizer, alias);
        resolve.Should().Throw<ArgumentException>();
        File.ReadAllText(paths.OrganizerConfig).Should().Be("user settings");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetShortPathName(string longPath, StringBuilder shortPath, uint length);
    [Theory]
    [InlineData("Storage")]
    [InlineData("storage/download")]
    public void DestinationCannotOverwriteInstallerStorage(string relativePath)
    {
        using var temp = new TemporaryDirectory();
        var policy = new InstallationPathPolicy(new InstallationPaths(temp.Path));
        Action resolve = () => policy.ResolveDestination(relativePath);
        resolve.Should().Throw<ArgumentException>();
    }
    [Theory]
    [InlineData("/absolute.7z")]
    [InlineData(@"C:\absolute.7z")]
    [InlineData(@"\\server\share\archive.7z")]
    [InlineData("../outside.7z")]
    [InlineData("a/b.7z")]
    [InlineData(@"a\b.7z")]
    [InlineData("archive.7z:stream")]
    [InlineData("CON.7z")]
    [InlineData("lpt1.7z")]
    [InlineData("COM¹.7z")]
    [InlineData("archive.7z.")]
    [InlineData("archive.7z ")]
    public void RejectsUnsafeArchiveNames(string fileName)
    {
        using var temp = new TemporaryDirectory();
        var root = Path.Combine(temp.Path, "install");
        var policy = new InstallationPathPolicy(new InstallationPaths(root));

        Action resolve = () => policy.ResolveArchiveFile(fileName);
        resolve.Should().Throw<ArgumentException>();
        policy.ResolveArchiveFile("archive.7z").Should().Be(Path.Combine(root, "Storage", "download", "archive.7z"));
    }

    [Fact]
    public void RejectsDestinationEscapeAndSiblingWithSamePrefix()
    {
        using var temp = new TemporaryDirectory();
        var root = Path.Combine(temp.Path, "install");
        var sibling = Path.Combine(temp.Path, "installer");
        var policy = new InstallationPathPolicy(new InstallationPaths(root));

        Action escape = () => policy.ResolveDestination("../installer");
        Action samePrefix = () => policy.EnsureContained(root, sibling);

        escape.Should().Throw<ArgumentException>();
        samePrefix.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("Organizer/mods")]
    [InlineData(@"Organizer\mods")]
    [InlineData("Organizer/mods/")]
    public void ResolvesNestedDestination(string relativePath)
    {
        using var temp = new TemporaryDirectory();
        var policy = new InstallationPathPolicy(new InstallationPaths(temp.Path));

        policy.ResolveDestination(relativePath).Should().Be(Path.Combine(temp.Path, "Organizer", "mods"));
    }

    [Fact]
    public void RejectsEscapeAndReparseDestination()
    {
        using var temp = new TemporaryDirectory();
        var root = Directory.CreateDirectory(Path.Combine(temp.Path, "install")).FullName;
        var outside = Directory.CreateDirectory(Path.Combine(temp.Path, "outside")).FullName;
        var sentinel = Path.Combine(outside, "sentinel.bin");
        byte[] original = [0, 0x7f, 0xff];
        File.WriteAllBytes(sentinel, original);
        var policy = new InstallationPathPolicy(new InstallationPaths(root));
        var junction = Path.Combine(root, "linked");
        CreateDirectoryLink(junction, outside);

        try
        {
            Action resolve = () => policy.ResolveDestination("linked/future");
            Action useLinkAsRoot = () => policy.EnsureContained(Path.Combine(junction, "future"), Path.Combine(junction, "future", "file"));

            resolve.Should().Throw<ArgumentException>();
            useLinkAsRoot.Should().Throw<ArgumentException>();
            File.ReadAllBytes(sentinel).Should().Equal(original);
        }
        finally
        {
            Directory.Delete(junction);
        }
    }

    private static void CreateDirectoryLink(string path, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(path, target);
            return;
        }

        var startInfo = new ProcessStartInfo {
            FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            Arguments = "/d /v:off /c mklink /J \"%TIANOMALY_TEST_LINK%\" \"%TIANOMALY_TEST_TARGET%\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.Environment["TIANOMALY_TEST_LINK"] = path;
        startInfo.Environment["TIANOMALY_TEST_TARGET"] = target;
        using var process = Process.Start(startInfo)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"Unable to create the test junction: {output} {error}");
    }
}
