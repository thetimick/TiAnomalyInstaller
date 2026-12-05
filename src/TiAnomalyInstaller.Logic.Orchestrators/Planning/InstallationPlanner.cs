using TiAnomalyInstaller.Logic.Services.Entities;
using Version = SemanticVersioning.Version;

namespace TiAnomalyInstaller.Logic.Orchestrators.Planning;

public interface IInstallationPlanner
{
    InstallationPlan Build(RemoteConfigEntity config, InstallationState state);
}

public sealed class InstallationPlanner : IInstallationPlanner
{
    public InstallationPlan Build(RemoteConfigEntity config, InstallationState state)
    {
        var target = Parse(config.Metadata.LatestVersion);
        var current = Version.TryParse(state.Version, out var parsed) ? parsed : null;
        if (current is not null && current > target) throw new InvalidDataException("Downgrade is not supported.");
        var complete = state.HasVanilla && state.HasOrganizer && state.HasOrganizerExecutable && !state.IsIncomplete;
        if (complete && current == target) return new(InstallationMode.NoOp, config.Metadata.LatestVersion, []);
        foreach (var patch in config.Archives.Patch)
        {
            if (patch.Patch is null || Parse(patch.Patch.FromVersion) >= Parse(patch.Patch.ToVersion) || Parse(patch.Patch.ToVersion) > target)
                throw new InvalidDataException("A patch is cyclic, downgrades, or exceeds the target version.");
        }

        if (complete && current is not null)
        {
            var update = Route(current, target, config.Archives.Patch);
            if (update is not null) return new(InstallationMode.Update, config.Metadata.LatestVersion, update);
        }
        if (config.Archives.Install.Count == 0) throw new InvalidDataException("A complete base installation is required.");
        Version baseVersion;
        if (config.SchemaVersion == "1.1") baseVersion = Parse(config.Metadata.BaseVersion);
        else
        {
            var versions = config.Archives.Install.Select(a => Parse(a.Version)).Distinct().ToList();
            if (versions.Count != 1) throw new InvalidDataException("Legacy base archive versions must agree.");
            baseVersion = versions[0];
        }
        if (baseVersion > target) throw new InvalidDataException("Base version exceeds target version.");
        var route = Route(baseVersion, target, config.Archives.Patch)
            ?? throw new InvalidDataException("No continuous patch route reaches the target version.");
        return new(state.IsIncomplete || current is not null ? InstallationMode.Repair : InstallationMode.Install,
            config.Metadata.LatestVersion, config.Archives.Install.Concat(route).ToList());
    }

    private static Version Parse(string? version) => Version.TryParse(version, out var parsed)
        ? parsed : throw new InvalidDataException("Invalid version: " + version);

    private static List<RemoteConfigEntity.ArchiveItemEntity>? Route(Version from, Version target,
        IReadOnlyList<RemoteConfigEntity.ArchiveItemEntity> patches)
    {
        var outgoing = patches.GroupBy(p => Parse(p.Patch!.FromVersion)).ToDictionary(g => g.Key, g => g.ToList());
        var vertices = patches.SelectMany(p => new[] { Parse(p.Patch!.FromVersion), Parse(p.Patch.ToVersion) })
            .Append(from).Append(target).Distinct().OrderByDescending(version => version);
        var counts = new Dictionary<Version, int> { [target] = 1 };
        var next = new Dictionary<Version, RemoteConfigEntity.ArchiveItemEntity>();
        foreach (var version in vertices)
        {
            if (version == target || !outgoing.TryGetValue(version, out var edges)) continue;
            var count = 0;
            foreach (var patch in edges)
            {
                var destination = Parse(patch.Patch!.ToVersion);
                if (!counts.TryGetValue(destination, out var suffixes) || suffixes == 0) continue;
                count = Math.Min(2, count + suffixes);
                next[version] = patch;
                if (count == 2) break;
            }
            counts[version] = count;
        }
        if (!counts.TryGetValue(from, out var routes) || routes == 0) return null;
        if (routes > 1) throw new InvalidDataException("Ambiguous patch route.");
        var result = new List<RemoteConfigEntity.ArchiveItemEntity>();
        for (var current = from; current != target;)
        {
            var patch = next[current];
            result.Add(patch);
            current = Parse(patch.Patch!.ToVersion);
        }
        return result;
    }
}
