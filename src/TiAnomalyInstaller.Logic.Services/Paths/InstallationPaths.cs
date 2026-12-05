using TiAnomalyInstaller.AppConstants;

namespace TiAnomalyInstaller.Logic.Services.Paths;

public interface IInstallationPaths
{
    string Root { get; }
    string Storage { get; }
    string Downloads { get; }
    string Staging { get; }
    string Vanilla { get; }
    string Organizer { get; }
    string OrganizerConfig { get; }
    string OrganizerExecutable { get; }
    string StorageFile { get; }
    string BackgroundFile { get; }
}

public sealed class InstallationPaths(string root) : IInstallationPaths
{
    public string Root { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    public string Storage => Path.Combine(Root, Constants.Storage);
    public string Downloads => Path.Combine(Storage, "download");
    public string Staging => Path.Combine(Storage, "staging");
    public string Vanilla => Path.Combine(Root, Constants.Vanilla);
    public string Organizer => Path.Combine(Root, Constants.Organizer);
    public string OrganizerConfig => Path.Combine(Organizer, "ModOrganizer.ini");
    public string OrganizerExecutable => Path.Combine(Organizer, "ModOrganizer.exe");
    public string StorageFile => Path.Combine(Storage, "storage.json");
    public string BackgroundFile => Path.Combine(Storage, "background.image");
}
