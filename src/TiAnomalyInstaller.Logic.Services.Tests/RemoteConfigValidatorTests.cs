using FluentAssertions;
using TiAnomalyInstaller.Logic.Services.Entities;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Validation;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public class RemoteConfigValidatorTests
{
    public static RemoteConfigEntity Valid() => new() {
        SchemaVersion = "1.0", Metadata = new() { Title = "Test", Profile = "Default", LatestVersion = "1.0.0" },
        Visual = new(), Size = new() { DownloadBytes = 10, InstallBytes = 20 },
        Archives = new() { Install = [new() { Version = "1.0.0", Url = "https://example.test/a.7z", FileName = "a.7z",
            ExtractToFolder = "Vanilla", Checksum = new() { Value = "0123456789ABCDEF0123456789ABCDEF" } }] }
    };

    [Theory]
    [InlineData("empty")]
    [InlineData("schema")]
    [InlineData("version")]
    [InlineData("hash")]
    [InlineData("size")]
    [InlineData("overflow")]
    [InlineData("path")]
    public void RejectsMalformedProfile(string defect)
    {
        var config = Valid();
        config = defect switch {
            "empty" => new(), "schema" => config with { SchemaVersion = "9.0" },
            "version" => config with { Metadata = config.Metadata with { LatestVersion = "broken" } },
            "hash" => config with { Archives = new() { Install = [config.Archives.Install[0] with { Checksum = new() { Value = "bad" } }] } },
            "size" => config with { Size = new() { DownloadBytes = -1 } },
            "overflow" => config with { Size = new() { DownloadBytes = long.MaxValue, InstallBytes = 1 } },
            "path" => config with { Archives = new() { Install = [config.Archives.Install[0] with { FileName = "../outside.7z" }] } },
            _ => config
        };
        var policy = new InstallationPathPolicy(new InstallationPaths(Path.GetTempPath()));
        Action validate = () => new RemoteConfigValidator(policy).Validate(config);
        validate.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void AcceptsLegacyProfile() => new RemoteConfigValidator(new InstallationPathPolicy(new InstallationPaths(Path.GetTempPath())))
        .Validate(Valid());

    [Theory]
    [InlineData("1.0.0-a..b")]
    [InlineData("1.0.0-01")]
    [InlineData("2147483648.0.0")]
    [InlineData("1.2147483648.0")]
    [InlineData("1.0.2147483648")]
    public void RejectsMalformedSemver(string version)
    {
        var config = Valid() with { Metadata = Valid().Metadata with { LatestVersion = version } };
        Action validate = () => new RemoteConfigValidator(new InstallationPathPolicy(new InstallationPaths(Path.GetTempPath()))).Validate(config);
        validate.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Schema11RequiresExplicitBaseAndArchiveSizes()
    {
        var legacy = Valid();
        var valid = legacy with {
            SchemaVersion = "1.1", Metadata = legacy.Metadata with { BaseVersion = "1.0.0" },
            Archives = new() { Install = [legacy.Archives.Install[0] with { DownloadBytes = 10, UnpackedBytes = 20 }] }
        };
        var validator = new RemoteConfigValidator(new InstallationPathPolicy(new InstallationPaths(Path.GetTempPath())));
        validator.Validate(valid);
        Action missingSizes = () => validator.Validate(valid with { Archives = legacy.Archives });
        missingSizes.Should().Throw<InvalidDataException>();
    }
}
