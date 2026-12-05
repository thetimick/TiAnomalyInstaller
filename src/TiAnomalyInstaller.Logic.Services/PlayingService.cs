// ⠀
// PlayingService.cs
// TiAnomalyInstaller.UI.Avalonia
// 
// Created by the_timick on 02.01.2026.
// ⠀

using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Processes;

namespace TiAnomalyInstaller.Logic.Services;

public interface IPlayingService
{
    public bool IsPlayingAvailable { get; }
    public bool IsRunning { get; }
    public event EventHandler? StateChanged;
    public Task PlayAsync(CancellationToken token = default);
}

public class PlayingService(
    IInstallationPaths paths,
    IInstallationPathPolicy pathPolicy,
    IProcessLauncher processLauncher
): IPlayingService, IDisposable
{
    private readonly Lock _processLock = new();
    private IGameProcess? _process;
    private bool _isWaiting;
    private bool _disposed;

    public event EventHandler? StateChanged;

    public bool IsRunning
    {
        get
        {
            lock (_processLock)
                return _process is not null;
        }
    }

    public bool IsPlayingAvailable
    {
        get
        {
            try
            {
                pathPolicy.EnsureContained(paths.Organizer, paths.OrganizerExecutable);
                return File.Exists(paths.OrganizerExecutable);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }

    public async Task PlayAsync(CancellationToken token = default)
    {
        IGameProcess process;
        lock (_processLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            token.ThrowIfCancellationRequested();
            if (_process is not null || !IsPlayingAvailable)
                return;

            pathPolicy.EnsureContained(paths.Organizer, paths.OrganizerExecutable);
            process = processLauncher.Start(paths.OrganizerExecutable, paths.Organizer);
            _process = process;
            _isWaiting = true;
            process.Exited += OnProcessExited;
        }

        try
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
            await process.WaitForExitAsync(token).ConfigureAwait(false);
        }
        finally
        {
            ReleaseExitedProcess(process, waitCompleted: true);
        }
    }

    private void OnProcessExited(object? sender, EventArgs args)
    {
        if (sender is IGameProcess process)
            ReleaseExitedProcess(process, waitCompleted: false);
    }

    public void Dispose()
    {
        lock (_processLock)
        {
            if (_disposed)
                return;

            _disposed = true;
            StateChanged = null;
            if (_process is { } process)
            {
                _process = null;
                process.Exited -= OnProcessExited;
                process.Dispose();
            }
        }

        GC.SuppressFinalize(this);
    }

    private void ReleaseExitedProcess(IGameProcess process, bool waitCompleted)
    {
        lock (_processLock)
        {
            if (!ReferenceEquals(process, _process))
                return;

            if (waitCompleted)
            {
                // HasExited can raise Exited synchronously. Keep the handle alive until it returns.
                var hasExited = process.HasExited;
                _isWaiting = false;
                if (!hasExited)
                    return;
            }
            else if (_isWaiting)
            {
                return;
            }

            process.Exited -= OnProcessExited;
            process.Dispose();
            _process = null;
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
