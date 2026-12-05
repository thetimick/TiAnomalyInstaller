namespace TiAnomalyInstaller.Logic.Services.Tests.Helpers;

internal sealed class TemporaryDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("TiAnomalyInstaller.Tests-").FullName;

    public void Dispose()
    {
        Directory.Delete(Path, recursive: true);
    }
}
