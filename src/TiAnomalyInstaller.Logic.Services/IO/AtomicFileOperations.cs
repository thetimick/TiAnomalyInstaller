using System.Text;
using TiAnomalyInstaller.Logic.Services.Paths;

namespace TiAnomalyInstaller.Logic.Services.IO;

public sealed class AtomicFileOperations(IInstallationPaths paths, IInstallationPathPolicy policy) : IAtomicFileOperations
{
    public string WriteTemp(string destination, string content)
    {
        policy.EnsureContained(paths.Root, destination);
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        policy.EnsureContained(paths.Root, temp);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        try
        {
            using var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.WriteThrough);
            stream.Write(Encoding.UTF8.GetBytes(content));
            stream.Flush(flushToDisk: true);
            return temp;
        }
        catch
        {
            try { Delete(temp); } catch { /* Preserve the original write failure. */ }
            throw;
        }
    }

    public async Task<string> WriteTempAsync(string destination, string content, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        policy.EnsureContained(paths.Root, destination);
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        policy.EnsureContained(paths.Root, temp);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        try
        {
            await using var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.Asynchronous | FileOptions.WriteThrough);
            await stream.WriteAsync(Encoding.UTF8.GetBytes(content), token).ConfigureAwait(false);
            await stream.FlushAsync(token).ConfigureAwait(false);
            stream.Flush(flushToDisk: true);
            token.ThrowIfCancellationRequested();
            return temp;
        }
        catch
        {
            try { Delete(temp); } catch { /* Preserve the original write failure. */ }
            throw;
        }
    }

    public void Replace(string temp, string destination, string backup)
    {
        policy.EnsureContained(paths.Root, temp);
        policy.EnsureContained(paths.Root, destination);
        policy.EnsureContained(paths.Root, backup);
        if (File.Exists(destination)) File.Replace(temp, destination, backup);
        else File.Move(temp, destination);
    }

    public void Delete(string path)
    {
        policy.EnsureContained(paths.Root, path);
        File.Delete(path);
    }
}
