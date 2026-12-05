// ⠀
// InstallOrchestrator.cs
// TiAnomalyInstaller.Logic.Orchestrators
// 
// Created by the_timick on 10.01.2026.
// ⠀

using System.Globalization;
using Humanizer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TiAnomalyInstaller.AppConstants.Localization;
using TiAnomalyInstaller.Logic.Orchestrators.Components;
using TiAnomalyInstaller.Logic.Orchestrators.Planning;
using TiAnomalyInstaller.Logic.Orchestrators.Entities;
using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.Logic.Services.Entities;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Services.SevenZip;


namespace TiAnomalyInstaller.Logic.Orchestrators;

public interface IInstallOrchestrator : IOrchestrator<InstallEventArgs>;

public partial class InstallOrchestrator(
    IStorageService storageService,
    IConfigService configService,
    IHashCheckerService hashCheckerService,
    ISevenZipService sevenZipService,
    IOrganizerService organizerService,
    ITransferService transferService,
    ILogger<InstallOrchestrator> logger,
    IServiceProvider provider,
    IInstallationPaths paths,
    IInstallationPathPolicy pathPolicy,
    IInstallationPlanner planner,
    IInstallationStateReader stateReader,
    IRequiredSpaceEstimator spaceEstimator,
    IDiskSpaceProvider diskSpace
): IInstallOrchestrator
{
    public event EventHandler<InstallEventArgs>? Handler;
    
    public async Task StartAsync(CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        // Достаем параметры
        var url = storageService.GetString(StorageServiceKey.ProfileUrl) ?? "";
        var config = await configService.ObtainRemoteConfigAsync(url, false, token);

        // Первоначальные проверки
        var plan = planner.Build(config, stateReader.Read());

        // Загружаем архивы и распаковываем

        var archives = plan.Archives;
        if (archives.Count == 0)
        {
            logger.LogInformation("Archives is empty");
            return;
        }

        if (archives.Select(a => a.FileName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != archives.Count)
            throw new InvalidDataException("Duplicate archive file names.");
        var runDirectory = Path.Combine(paths.Staging, Guid.NewGuid().ToString("N"));
        var prepared = archives.Select((archive, index) => new PreparedArchive(
            index.ToString(CultureInfo.InvariantCulture), archive, pathPolicy.ResolveArchiveFile(archive.FileName),
            Path.Combine(runDirectory, index.ToString(CultureInfo.InvariantCulture)))).ToList();
        foreach (var item in prepared)
            pathPolicy.ResolveDestination(item.Archive.ExtractToFolder);

        var verified = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in prepared)
        {
            token.ThrowIfCancellationRequested();
            if (File.Exists(item.DownloadPath) && await hashCheckerService.OnFileAsync(item.DownloadPath, item.Archive.Checksum.Value, token))
                verified.Add(item.Archive.FileName);
        }
        var required = spaceEstimator.Estimate(plan, config, verified);
        Handler?.Invoke(this, new InstallEventArgs {
            Type = InstallEventArgs.InstallType.Merge, Identifier = "space",
            Title = string.Format(CultureInfo.CurrentCulture,
                config.SchemaVersion == "1.0" ? Strings.mw_progress_title_space_legacy : Strings.mw_progress_title_space_exact,
                new ByteSize(required)), IsIndeterminate = true
        });
        if (diskSpace.GetAvailableBytes(paths.Root) < required) throw new FreeSpaceIsNotAvailableException();
        try
        {
            await Parallel.ForEachAsync(prepared,
                new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token },
                async (item, cancellation) => {
                    await DownloadArchiveAsync(item, verified.Contains(item.Archive.FileName), cancellation);
                });
            await Parallel.ForEachAsync(prepared,
                new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token },
                async (item, cancellation) => {
                    await UnpackArchiveAsync(item, cancellation);
                    Handler?.Invoke(this, new InstallEventArgs {
                        Type = InstallEventArgs.InstallType.Complete, Identifier = item.Id, IsCompleted = true
                    });
                });
            token.ThrowIfCancellationRequested();
            Handler?.Invoke(this, new InstallEventArgs {
                Type = InstallEventArgs.InstallType.Merge, Identifier = "merge",
                Title = Strings.mw_progress_title_finalization, IsIndeterminate = true
            });
            storageService.ApplyAndSave(new Dictionary<StorageServiceKey, object?> { [StorageServiceKey.InstallationIncomplete] = true });
            foreach (var item in prepared)
            {
                token.ThrowIfCancellationRequested();
                pathPolicy.EnsureTreeContained(paths.Staging, item.StagingPath);
                var destination = pathPolicy.ResolveDestination(item.Archive.ExtractToFolder);
                await transferService.MoveDirectory(item.StagingPath, destination, token);
            }
        }
        finally
        {
            try
            {
                pathPolicy.EnsureTreeContained(paths.Staging, runDirectory);
                if (Directory.Exists(runDirectory)) Directory.Delete(runDirectory, recursive: true);
            }
            catch (Exception ex) { logger.LogWarning(ex, "Could not remove run staging {Directory}", runDirectory); }
        }
        // Правим конфиг MO2
        await organizerService.ConfigureAsync(config.Metadata.Profile, token);
        var result = stateReader.Read();
        if (!result.HasVanilla || !result.HasOrganizer || !result.HasOrganizerExecutable)
            throw new InvalidDataException("The installation is incomplete: required game files or Mod Organizer are missing.");
        
        // Правим версию в локальном конфиге
        token.ThrowIfCancellationRequested();
        storageService.ApplyAndSave(new Dictionary<StorageServiceKey, object?> {
            [StorageServiceKey.Version] = plan.TargetVersion,
            [StorageServiceKey.InstalledProfileUrl] = url,
            [StorageServiceKey.InstallationIncomplete] = null
        });
    }
}

// Private Methods

public partial class InstallOrchestrator
{
    private async Task DownloadArchiveAsync(PreparedArchive item, bool verified, CancellationToken token)
    {
        var archive = item.Archive;
        var fileName = pathPolicy.ResolveArchiveFile(archive.FileName);

        token.ThrowIfCancellationRequested();
        pathPolicy.EnsureContained(paths.Downloads, fileName);
        if (verified) return;
        if (File.Exists(fileName)) File.Delete(fileName);
        using var scope = provider.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IDownloaderService>();
        service.Handler = new Progress<DownloaderProgressEntity>(InternalHandler);
        pathPolicy.EnsureContained(paths.Downloads, fileName);
        try
        {
            await service.DownloadFileAsync(archive.Url, fileName, token);
        }
        finally
        {
            service.Handler = null;
        }
        token.ThrowIfCancellationRequested();
        if (!await hashCheckerService.OnFileAsync(fileName, archive.Checksum.Value, token))
        {
            pathPolicy.EnsureContained(paths.Downloads, fileName);
            var error = new InvalidDataException($"Checksum mismatch: {archive.FileName}");
            try { File.Delete(fileName); }
            catch (Exception ex) { logger.LogWarning(ex, "Could not remove invalid archive {File}", fileName); }
            throw error;
        }
        
        return;
        
        void InternalHandler(DownloaderProgressEntity entity)
        {
            if (entity.Result.IsCompleted)
                return;
            
            var received = new ByteSize(entity.ReceivedBytesSize).ToString();
            var total = new ByteSize(entity.TotalBytesToReceive).ToString();
            var speed = new ByteSize(entity.AverageBytesPerSecondSpeed).ToString();
            var eta = (int)Math.Ceiling((entity.TotalBytesToReceive - entity.ReceivedBytesSize) / entity.AverageBytesPerSecondSpeed);
            var etaAsString = TimeSpan.FromSeconds(eta).Humanize(precision: 1, minUnit: TimeUnit.Second, maxUnit: TimeUnit.Day, culture: CultureInfo.CurrentCulture);
            
            Handler?.Invoke(this, new InstallEventArgs {
                Type = InstallEventArgs.InstallType.Download,
                Identifier = item.Id,
                Title = string.Format(Strings.mw_progress_title_download, archive.FileName, $"{entity.ProgressPercentage:F}", received, total, speed, etaAsString),
                Value = entity.ProgressPercentage
            });
        }
    }
    
    private async Task UnpackArchiveAsync(PreparedArchive item, CancellationToken token)
    {
        var archive = item.Archive;
        var fileName = pathPolicy.ResolveArchiveFile(archive.FileName);
        var directory = item.StagingPath;
        
        if (!File.Exists(fileName))
            throw new FileNotFoundException(fileName);
        
        pathPolicy.EnsureTreeContained(paths.Staging, directory);
        await sevenZipService.ToFolderAsync(
            fileName, 
            directory,
            new Progress<byte>(value => {
                Handler?.Invoke(this, new InstallEventArgs {
                    Type = InstallEventArgs.InstallType.Unpack,
                    Identifier = item.Id,
                    Title = string.Format(Strings.mw_progress_title_unpack, archive.FileName, value),
                    Value = value
                });
            }), 
            token
        );
    }


}

// Private Methods

// Private Methods (Logger)

public partial class InstallOrchestrator
{
    [LoggerMessage(LogLevel.Information, "{msg}")]
    private partial void LogInfo(string msg);
    
    [LoggerMessage(LogLevel.Error)]
    private partial void LogError(Exception ex);
}

// Extensions

public partial class InstallOrchestrator
{
    public class FreeSpaceIsNotAvailableException(
        string message = "Not enough free disk space."
    ) : Exception(message);
}
