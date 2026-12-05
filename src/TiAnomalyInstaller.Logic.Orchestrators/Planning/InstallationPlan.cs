using TiAnomalyInstaller.Logic.Services.Entities;

namespace TiAnomalyInstaller.Logic.Orchestrators.Planning;

public enum InstallationMode { NoOp, Install, Update, Repair }

public sealed record InstallationPlan(InstallationMode Mode, string TargetVersion,
    IReadOnlyList<RemoteConfigEntity.ArchiveItemEntity> Archives);
