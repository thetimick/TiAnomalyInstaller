namespace TiAnomalyInstaller.Logic.Services.IO;

public interface IAtomicFileOperations
{
    string WriteTemp(string destination, string content);
    Task<string> WriteTempAsync(string destination, string content, CancellationToken token);
    void Replace(string temp, string destination, string backup);
    void Delete(string path);
}
