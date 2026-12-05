using TiAnomalyInstaller.Logic.Services.Entities;
using TiAnomalyInstaller.Logic.Services.Paths;
using System.Text.RegularExpressions;

namespace TiAnomalyInstaller.Logic.Services.Validation;

public interface IRemoteConfigValidator
{
    void Validate(RemoteConfigEntity config);
}

public sealed class RemoteConfigValidator(IInstallationPathPolicy pathPolicy) : IRemoteConfigValidator
{
    public void Validate(RemoteConfigEntity config)
    {
        try
        {
            Require(config is not null && config.SchemaVersion is "1.0" or "1.1", "Unsupported schema_version.");
            Require(config!.Metadata is not null && config.Visual is not null && config.Size is not null && config.Archives is not null,
                "Missing profile section.");
            Require(!string.IsNullOrWhiteSpace(config.Metadata.Title) && !string.IsNullOrWhiteSpace(config.Metadata.Profile), "Missing title/profile.");
            Require(IsVersion(config.Metadata.LatestVersion), "Invalid latest_version.");
            if (config.SchemaVersion == "1.1") Require(IsVersion(config.Metadata.BaseVersion), "Invalid base_version.");
            Require(config.Size.DownloadBytes >= 0 && config.Size.InstallBytes >= 0, "Negative size.");
            _ = checked(config.Size.DownloadBytes + config.Size.InstallBytes);
            Require(config.Archives.Install is not null && config.Archives.Patch is not null, "Missing archive list.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long archiveSizes = 0;
            foreach (var archive in config.Archives.Install.Concat(config.Archives.Patch))
            {
                Require(archive is not null, "Null archive.");
                Require(Uri.TryCreate(archive!.Url, UriKind.Absolute, out var url) && url.Scheme is "http" or "https", "Invalid archive URL.");
                pathPolicy.ResolveArchiveFile(archive.FileName);
                pathPolicy.ResolveDestination(archive.ExtractToFolder);
                Require(names.Add(archive.FileName), "Duplicate archive file name.");
                Require(archive.Checksum is not null && archive.Checksum.Algorithm == RemoteConfigEntity.ArchiveItemEntity.ChecksumEntity.ChecksumAlgorithmEnum.MD5 &&
                    Regex.IsMatch(archive.Checksum.Value ?? "", "\\A[0-9a-fA-F]{32}\\z"), "Invalid MD5 checksum.");
                if (config.SchemaVersion == "1.1")
                {
                    Require(archive.DownloadBytes is >= 0 && archive.UnpackedBytes is >= 0, "Schema 1.1 requires archive sizes.");
                    archiveSizes = checked(archiveSizes + archive.DownloadBytes!.Value + archive.UnpackedBytes!.Value);
                }
            }
            foreach (var archive in config.Archives.Install)
                Require(config.SchemaVersion == "1.1" && archive.Version is null || IsVersion(archive.Version), "Invalid base archive version.");
            foreach (var archive in config.Archives.Patch)
                Require(archive.Patch is not null && IsVersion(archive.Patch.FromVersion) && IsVersion(archive.Patch.ToVersion), "Invalid patch versions.");
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or NullReferenceException)
        {
            throw new InvalidDataException("Invalid installation profile: " + ex.Message, ex);
        }
    }

    private static bool IsVersion(string? value) => value is not null &&
        SemanticVersioning.Version.TryParse(value, out _) &&
        Regex.IsMatch(value, @"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*))*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?\z");

    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
