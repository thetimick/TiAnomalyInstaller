using TiAnomalyInstaller.Logic.Services.Entities;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Validation;
using TiAnomalyInstaller.Logic.Services.Tests.Helpers;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public class TemplateProfileTests
{
    [Theory]
    [InlineData("config.yml")]
    [InlineData("config.v1.1.yml")]
    public void OfficialTemplateIsAcceptedWithoutAnyHttpRequest(string file)
    {
        using var root = new TemporaryDirectory();
        var config = new DeserializerBuilder().WithNamingConvention(UnderscoredNamingConvention.Instance).Build()
            .Deserialize<RemoteConfigEntity>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", file)));
        new RemoteConfigValidator(new InstallationPathPolicy(new InstallationPaths(root.Path))).Validate(config);
    }
}
