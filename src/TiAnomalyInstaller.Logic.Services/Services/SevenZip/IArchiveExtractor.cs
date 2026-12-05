using System.ComponentModel;

namespace TiAnomalyInstaller.Logic.Services.Services.SevenZip;

public sealed class ArchiveEntryStartedEventArgs(string relativePath) : CancelEventArgs
{
    public string RelativePath { get; } = relativePath;
}

public interface IArchiveExtractor : IDisposable
{
    event EventHandler<ArchiveEntryStartedEventArgs>? FileStarted;
    event EventHandler<byte>? ProgressChanged;
    Task ExtractAsync(string destination);
}
