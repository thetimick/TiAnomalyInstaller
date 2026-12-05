using FluentAssertions;
using TiAnomalyInstaller.Logic.Orchestrators.Planning;

namespace TiAnomalyInstaller.Logic.Orchestrators.Tests;

public class RequiredSpaceEstimatorTests
{
    [Fact]
    public void LegacyUsesConservativeTotalAndCheckedSum()
    {
        var config = InstallationPlannerTests.Config(("1.0.0", "1.2.0"));
        var plan = new InstallationPlan(InstallationMode.Update, "1.2.0", config.Archives.Patch);
        var estimator = new RequiredSpaceEstimator();
        estimator.Estimate(plan, config, new HashSet<string> { config.Archives.Patch[0].FileName }).Should().Be(300);
        Action overflow = () => estimator.Estimate(plan, config with { Size = new() { DownloadBytes = long.MaxValue, InstallBytes = 1 } }, new HashSet<string>());
        overflow.Should().Throw<OverflowException>();
    }
    [Theory]
    [InlineData(false, 314572800L)]
    [InlineData(true, 209715200L)]
    public void PatchEstimateCountsDownloadAndUnpackedBytes(bool cached, long expected)
    {
        var config = InstallationPlannerTests.Config(("1.0.0", "1.2.0")) with { SchemaVersion = "1.1" };
        var patch = config.Archives.Patch[0] with { DownloadBytes = 104857600, UnpackedBytes = 209715200 };
        var plan = new InstallationPlan(InstallationMode.Update, "1.2.0", [patch]);
        new RequiredSpaceEstimator().Estimate(plan, config, cached ? new HashSet<string> { patch.FileName } : new HashSet<string>())
            .Should().Be(expected);
    }
}
