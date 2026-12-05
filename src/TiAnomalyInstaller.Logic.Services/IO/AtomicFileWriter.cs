using Microsoft.Extensions.Logging;

namespace TiAnomalyInstaller.Logic.Services.IO;

public interface IAtomicFileWriter
{
    void Write(string path, string content);
    Task WriteAsync(string path, string content, CancellationToken token);
}

public sealed class AtomicFileWriter(IAtomicFileOperations files, ILogger<AtomicFileWriter> logger) : IAtomicFileWriter
{
    public void Write(string path, string content)
    {
        string? temp = null;
        try { temp = files.WriteTemp(path, content); files.Replace(temp, path, path + ".bak"); }
        finally { Clean(temp); }
    }

    public async Task WriteAsync(string path, string content, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string? temp = null;
        try
        {
            temp = await files.WriteTempAsync(path, content, token);
            token.ThrowIfCancellationRequested();
            files.Replace(temp, path, path + ".bak");
        }
        finally { Clean(temp); }
    }

    private void Clean(string? temp)
    {
        if (temp is null) return;
        try { files.Delete(temp); }
        catch (Exception ex) { logger.LogWarning(ex, "Could not remove temporary file {File}", temp); }
    }
}
