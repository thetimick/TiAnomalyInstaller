// ⠀
// SharpSevenZipExtractorFactory.cs
// TiAnomalyInstaller.Logic.Services
// 
// Created by the_timick on 01.02.2026.
// ⠀

using SharpSevenZip;

namespace TiAnomalyInstaller.Logic.Services.Services.SevenZip;

public interface ISharpSevenZipExtractorFactory
{
    public IArchiveExtractor MakeExtractor(string fileName);
}

public class SharpSevenZipExtractorFactory: ISharpSevenZipExtractorFactory
{
    public IArchiveExtractor MakeExtractor(string fileName)
    {
        return new ArchiveExtractor(fileName);
    }
}
internal sealed class ArchiveExtractor : IArchiveExtractor
{
    private readonly SharpSevenZipExtractor _extractor;
    public event EventHandler<ArchiveEntryStartedEventArgs>? FileStarted;
    public event EventHandler<byte>? ProgressChanged;

    public ArchiveExtractor(string fileName)
    {
        _extractor = new SharpSevenZipExtractor(fileName);
        _extractor.FileExtractionStarted += OnFileStarted;
        _extractor.Extracting += OnProgress;
    }

    public async Task ExtractAsync(string destination)
    {
        foreach (var file in _extractor.ArchiveFileData)
        {
            var args = new ArchiveEntryStartedEventArgs(file.FileName) {
                Cancel = ((FileAttributes)file.Attributes & FileAttributes.ReparsePoint) != 0
            };
            FileStarted?.Invoke(this, args);
            if (args.Cancel) throw new InvalidDataException("Archive extraction was stopped before writing an entry.");
        }
        await _extractor.ExtractArchiveAsync(destination);
    }

    private void OnFileStarted(object? sender, SharpSevenZip.EventArguments.FileInfoEventArgs args)
    {
        var entry = new ArchiveEntryStartedEventArgs(args.FileInfo.FileName);
        if (((FileAttributes)args.FileInfo.Attributes & FileAttributes.ReparsePoint) != 0)
            entry.Cancel = true;
        FileStarted?.Invoke(this, entry);
        args.Cancel = entry.Cancel;
    }

    private void OnProgress(object? sender, SharpSevenZip.EventArguments.ProgressEventArgs args) =>
        ProgressChanged?.Invoke(this, args.PercentDone);

    public void Dispose()
    {
        _extractor.FileExtractionStarted -= OnFileStarted;
        _extractor.Extracting -= OnProgress;
        _extractor.Dispose();
    }
}
