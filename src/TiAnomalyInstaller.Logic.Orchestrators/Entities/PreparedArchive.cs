using TiAnomalyInstaller.Logic.Services.Entities;

namespace TiAnomalyInstaller.Logic.Orchestrators.Entities;

public sealed record PreparedArchive(string Id, RemoteConfigEntity.ArchiveItemEntity Archive,
    string DownloadPath, string StagingPath);
