using FluentAssertions;
using TiAnomalyInstaller.Logic.Orchestrators.Planning;
using TiAnomalyInstaller.Logic.Services.Entities;

namespace TiAnomalyInstaller.Logic.Orchestrators.Tests;

public class InstallationPlannerTests
{
    public static RemoteConfigEntity Config(params (string From, string To)[] patches) => new() {
        SchemaVersion = "1.0", Metadata = new() { LatestVersion = "1.2.0", Title = "Test", Profile = "Default" },
        Visual = new(), Size = new() { DownloadBytes = 100, InstallBytes = 200 },
        Archives = new() {
            Install = [new() { Version = "1.0.0", FileName = "base.7z", ExtractToFolder = "Vanilla", Checksum = new() { Value = "base" } }],
            Patch = patches.Select(p => new RemoteConfigEntity.ArchiveItemEntity {
                FileName = p.From + "-" + p.To + ".7z", ExtractToFolder = "Vanilla", Patch = new() { FromVersion = p.From, ToVersion = p.To },
                Checksum = new() { Value = "patch" }
            }).ToList()
        }
    };

    [Fact]
    public void UnsortedPatchesAreOrderedByContinuousRoute()
    {
        var plan = new InstallationPlanner().Build(Config(("1.1.0", "1.2.0"), ("1.0.0", "1.1.0")),
            new("1.0.0", true, true, true, false));
        plan.Mode.Should().Be(InstallationMode.Update);
        plan.Archives.Select(a => a.Patch!.FromVersion).Should().Equal("1.0.0", "1.1.0");
    }

    [Theory]
    [InlineData("gap")]
    [InlineData("cycle")]
    [InlineData("ambiguous")]
    [InlineData("downgrade")]
    public void InvalidRouteCannotReportSuccess(string defect)
    {
        var config = defect switch {
            "cycle" => Config(("1.0.0", "1.1.0"), ("1.1.0", "1.0.0")),
            "ambiguous" => Config(("1.0.0", "1.2.0"), ("1.0.0", "1.1.0"), ("1.1.0", "1.2.0")),
            _ => Config(("1.1.0", "1.2.0"))
        };
        var state = new InstallationState(defect == "downgrade" ? "2.0.0" : "1.0.0", true, true, true, false);
        Action build = () => new InstallationPlanner().Build(config, state);
        build.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(true, true, true, false, InstallationMode.NoOp)]
    [InlineData(true, false, false, false, InstallationMode.Repair)]
    [InlineData(true, true, true, true, InstallationMode.Repair)]
    public void MissingFilesOrMarkerRequireRepair(bool vanilla, bool organizer, bool exe, bool incomplete, InstallationMode expected)
    {
        var plan = new InstallationPlanner().Build(Config(("1.0.0", "1.2.0")), new("1.2.0", vanilla, organizer, exe, incomplete));
        plan.Mode.Should().Be(expected);
    }
}
