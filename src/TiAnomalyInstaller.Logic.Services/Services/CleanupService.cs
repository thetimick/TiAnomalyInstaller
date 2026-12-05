// ⠀
// CleanupService.cs
// TiAnomalyInstaller.Logic.Services
// 
// Created by the_timick on 01.02.2026.
// ⠀

using TiAnomalyInstaller.Logic.Services.Paths;

namespace TiAnomalyInstaller.Logic.Services.Services;

public interface ICleanupService
{
    Task RemoveGameAsync(CancellationToken token);
    Task RemoveArchivesAsync(CancellationToken token);
}

public class CleanupService(
    IStorageService storage,
    IInstallationPaths paths,
    IInstallationPathPolicy pathPolicy
): ICleanupService
{
    public Task RemoveGameAsync(CancellationToken token) =>
        Task.Run(() =>
        {
            string[] directories = [paths.Vanilla, paths.Organizer];
            ValidateDirectories(directories, token);
            token.ThrowIfCancellationRequested();
            storage.ApplyAndSave(new Dictionary<StorageServiceKey, object?>
            {
                [StorageServiceKey.InstallationIncomplete] = true
            });

            RemoveDirectories(directories, token);

            storage.ApplyAndSave(new Dictionary<StorageServiceKey, object?>
            {
                [StorageServiceKey.Version] = null,
                [StorageServiceKey.InstallationIncomplete] = null
            });
        }, token);

    public Task RemoveArchivesAsync(CancellationToken token) =>
        Task.Run(() =>
        {
            string[] directories = [paths.Downloads, paths.Staging];
            ValidateDirectories(directories, token);
            RemoveDirectories(directories, token);
        }, token);

    private void ValidateDirectories(string[] directories, CancellationToken token)
    {
        foreach (var directory in directories)
        {
            if (Path.GetRelativePath(paths.Root, directory) == ".")
                throw new ArgumentException("The installation root cannot be removed.", nameof(directory));
            pathPolicy.EnsureTreeContained(paths.Root, directory, token);
        }
    }

    private void RemoveDirectories(string[] directories, CancellationToken token)
    {
        foreach (var directory in directories)
            RemoveDirectory(directory, token);
    }

    private void RemoveDirectory(string directory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        pathPolicy.EnsureContained(paths.Root, directory);
        if (!Directory.Exists(directory))
            return;

        foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
        {
            token.ThrowIfCancellationRequested();
            if (entry is DirectoryInfo)
            {
                RemoveDirectory(entry.FullName, token);
            }
            else
            {
                pathPolicy.EnsureContained(paths.Root, entry.FullName);
                token.ThrowIfCancellationRequested();
                entry.Delete();
            }
        }

        token.ThrowIfCancellationRequested();
        pathPolicy.EnsureContained(paths.Root, directory);
        token.ThrowIfCancellationRequested();
        Directory.Delete(directory);
    }
}
