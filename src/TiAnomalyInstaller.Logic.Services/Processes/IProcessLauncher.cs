using System.Diagnostics;

namespace TiAnomalyInstaller.Logic.Services.Processes;

public interface IProcessLauncher
{
    IGameProcess Start(string executable, string workingDirectory);
}

public interface IGameProcess : IDisposable
{
    bool HasExited { get; }
    event EventHandler? Exited;
    Task WaitForExitAsync(CancellationToken token);
}

public sealed class SystemProcessLauncher : IProcessLauncher
{
    public IGameProcess Start(string executable, string workingDirectory)
    {
        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false
            },
            EnableRaisingEvents = true
        };
        var gameProcess = new SystemGameProcess(process);

        try
        {
            if (!process.Start())
                throw new InvalidOperationException("The Mod Organizer process could not be started.");
            return gameProcess;
        }
        catch
        {
            gameProcess.Dispose();
            throw;
        }
    }

    private sealed class SystemGameProcess : IGameProcess
    {
        private readonly Process _process;

        public SystemGameProcess(Process process)
        {
            _process = process;
            _process.Exited += OnExited;
        }

        public bool HasExited => _process.HasExited;
        public event EventHandler? Exited;
        public Task WaitForExitAsync(CancellationToken token) => _process.WaitForExitAsync(token);

        public void Dispose()
        {
            _process.Exited -= OnExited;
            _process.Dispose();
        }

        private void OnExited(object? sender, EventArgs args) => Exited?.Invoke(this, args);
    }
}
