using TiAnomalyInstaller.Logic.Services.Entities;

namespace TiAnomalyInstaller.Logic.Orchestrators.Planning;

public interface IRequiredSpaceEstimator
{
    long Estimate(InstallationPlan plan, RemoteConfigEntity config, IReadOnlySet<string> verifiedCachedFiles);
}

public sealed class RequiredSpaceEstimator : IRequiredSpaceEstimator
{
    public long Estimate(InstallationPlan plan, RemoteConfigEntity config, IReadOnlySet<string> verifiedCachedFiles)
    {
        if (plan.Mode == InstallationMode.NoOp) return 0;
        if (config.SchemaVersion == "1.0") return checked(config.Size.DownloadBytes + config.Size.InstallBytes);
        long required = 0;
        foreach (var archive in plan.Archives)
        {
            if (archive.DownloadBytes is not >= 0 || archive.UnpackedBytes is not >= 0)
                throw new InvalidDataException("Archive sizes are required for schema 1.1.");
            required = checked(required + archive.UnpackedBytes.Value);
            if (!verifiedCachedFiles.Contains(archive.FileName)) required = checked(required + archive.DownloadBytes.Value);
        }
        return required;
    }
}

public interface IDiskSpaceProvider { long GetAvailableBytes(string root); }
public sealed class DiskSpaceProvider : IDiskSpaceProvider
{
    public long GetAvailableBytes(string root) => new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace;
}
