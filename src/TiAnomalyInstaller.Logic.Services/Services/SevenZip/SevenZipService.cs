// ⠀
// SevenZipService.cs
// TiAnomalyInstaller.Logic.Services
// 
// Created by the_timick on 08.01.2026.
// ⠀

using TiAnomalyInstaller.Logic.Services.Paths;

namespace TiAnomalyInstaller.Logic.Services.Services.SevenZip;

/// <summary>
/// Wrapper над SharpSevenZip
/// </summary>
public interface ISevenZipService
{
    public Task ToFolderAsync(string fileName, string folderName, IProgress<byte> progress, CancellationToken token);
}

public class SevenZipService(ISharpSevenZipExtractorFactory factory, IInstallationPaths paths,
    IInstallationPathPolicy pathPolicy): ISevenZipService
{
    public async Task ToFolderAsync(string fileName, string folderName, IProgress<byte> progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        pathPolicy.EnsureContained(paths.Downloads, fileName);
        pathPolicy.EnsureTreeContained(paths.Staging, folderName);
        using var extractor = factory.MakeExtractor(fileName);
        InvalidDataException? invalidEntry = null;
        extractor.FileStarted += OnFileStarted;
        extractor.ProgressChanged += OnProgress;
        try
        {
            try { await extractor.ExtractAsync(folderName); }
            catch when (invalidEntry is not null || token.IsCancellationRequested)
            {
                if (invalidEntry is not null) throw invalidEntry;
                token.ThrowIfCancellationRequested();
                throw;
            }
            if (invalidEntry is not null) throw invalidEntry;
            token.ThrowIfCancellationRequested();
        }
        finally
        {
            extractor.FileStarted -= OnFileStarted;
            extractor.ProgressChanged -= OnProgress;
        }

        void OnProgress(object? sender, byte value)
        {
            if (!token.IsCancellationRequested) progress.Report(value);
        }

        void OnFileStarted(object? sender, ArchiveEntryStartedEventArgs args)
        {
            if (token.IsCancellationRequested || invalidEntry is not null) { args.Cancel = true; return; }
            try
            {
                var name = args.RelativePath.TrimEnd('/', '\\');
                var target = Path.Combine(folderName, name.Replace('/', Path.DirectorySeparatorChar));
                pathPolicy.EnsureContained(folderName, target);
                if (args.Cancel) throw new ArgumentException("Archive contains a reparse point.");
            }
            catch (ArgumentException ex)
            {
                args.Cancel = true;
                invalidEntry = new InvalidDataException("Unsafe archive entry: " + args.RelativePath, ex);
            }
        }
    }
}
