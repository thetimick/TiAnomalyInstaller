// ⠀
// TransferService.cs
// TiAnomalyInstaller.Logic.Services
// 
// Created by the_timick on 12.01.2026.
// ⠀

using TiAnomalyInstaller.Logic.Services.Paths;

namespace TiAnomalyInstaller.Logic.Services;

public interface ITransferService
{
    Task MoveDirectory(string source, string destination, CancellationToken token);
}

public partial class TransferService(IInstallationPaths paths, IInstallationPathPolicy pathPolicy): ITransferService
{
    public async Task MoveDirectory(string source, string destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await Task.Run(() => {
            MoveFolderContents(source, destination, token);
            token.ThrowIfCancellationRequested();
            DeleteSourceDirectory(source, token);
        }, token);
    }
}

// Private Methods

public partial class TransferService
{
    private void MoveFolderContents(string sourceDir, string targetDir, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        pathPolicy.EnsureContained(paths.Staging, sourceDir);
        EnsureTransferDestination(targetDir);
        if (!Directory.Exists(sourceDir))
            return;

        Directory.CreateDirectory(targetDir);

        var files = Directory.GetFiles(sourceDir, "*", SearchOption.TopDirectoryOnly);
        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file);
            var destFile = Path.Combine(targetDir, fileName);

            token.ThrowIfCancellationRequested();
            {
                pathPolicy.EnsureContained(paths.Staging, file);
                EnsureTransferDestination(destFile);
                token.ThrowIfCancellationRequested();
                if (string.Equals(destFile, paths.OrganizerConfig,
                        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                {
                    // The installer creates or edits this file after merging, preserving the user's settings.
                    File.Delete(file);
                }
                else File.Move(file, destFile, overwrite: true);
            }
        }

        var directories = Directory.GetDirectories(sourceDir);
        foreach (var dir in directories)
        {
            var dirName = Path.GetFileName(dir);
            var destDir = Path.Combine(targetDir, dirName);
            
            MoveFolderContents(dir, destDir, token);
            token.ThrowIfCancellationRequested();
            DeleteSourceDirectory(dir, token);
        }
    }

    private void EnsureTransferDestination(string destination)
    {
        pathPolicy.EnsureContained(paths.Root, destination);
        var relative = Path.GetRelativePath(paths.Root, destination);
        pathPolicy.ResolveDestination(relative);
        var relativeToStaging = Path.GetRelativePath(paths.Staging, destination);
        if (!Path.IsPathRooted(relativeToStaging) && relativeToStaging != ".." &&
            !relativeToStaging.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("The transfer destination overlaps the staging directory.", nameof(destination));
        }
    }

    private void DeleteSourceDirectory(string directory, CancellationToken token)
    {
        pathPolicy.EnsureContained(paths.Staging, directory);
        token.ThrowIfCancellationRequested();
        if (Directory.Exists(directory))
            Directory.Delete(directory);
    }
}
