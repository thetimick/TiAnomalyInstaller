using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.Logic.Services.Paths;

namespace TiAnomalyInstaller.Logic.Orchestrators.Planning;

public sealed record InstallationState(string? Version, bool HasVanilla, bool HasOrganizer,
    bool HasOrganizerExecutable, bool IsIncomplete);

public interface IInstallationStateReader { InstallationState Read(); }

public sealed class InstallationStateReader(IInstallationPaths paths, IInstallationPathPolicy policy,
    IStorageService storage) : IInstallationStateReader
{
    public InstallationState Read()
    {
        policy.EnsureContained(paths.Root, paths.Vanilla);
        policy.EnsureContained(paths.Root, paths.OrganizerExecutable);
        var installedProfile = storage.GetString(StorageServiceKey.InstalledProfileUrl);
        var profileChanged = installedProfile is not null &&
            !string.Equals(installedProfile, storage.GetString(StorageServiceKey.ProfileUrl), StringComparison.Ordinal);
        return new(profileChanged ? null : storage.GetString(StorageServiceKey.Version), Directory.Exists(paths.Vanilla),
            Directory.Exists(paths.Organizer), File.Exists(paths.OrganizerExecutable),
            profileChanged || storage.GetBool(StorageServiceKey.InstallationIncomplete));
    }
}
