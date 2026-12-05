// ⠀
// WatcherService.cs
// TiAnomalyInstaller.Logic.Services
// 
// Created by the_timick on 08.01.2026.
// ⠀

using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;

namespace TiAnomalyInstaller.Logic.Services;

public interface IWatcherService : IDisposable
{
    public IReadOnlyDictionary<string, bool> FolderStates { get; }

    public event EventHandler<string> FolderAppeared;
    public event EventHandler<string> FolderDisappeared;

    public void Start(string parentPath, params string[] folderNames);
    public void Stop();
}

public sealed class WatcherService(ILogger<WatcherService> logger) : IWatcherService
{
    private readonly Lock _stateLock = new();
    private volatile FileSystemWatcher? _watcher;
    private Dictionary<string, bool> _folderStates = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, bool> FolderStates
    {
        get
        {
            lock (_stateLock)
                return new ReadOnlyDictionary<string, bool>(new Dictionary<string, bool>(_folderStates, _folderStates.Comparer));
        }
    }

    public event EventHandler<string>? FolderAppeared;
    public event EventHandler<string>? FolderDisappeared;

    public void Start(string parentPath, params string[] folderNames)
    {
        lock (_stateLock)
        {
            if (_watcher is not null)
                return;

            if (!Directory.Exists(parentPath))
                throw new DirectoryNotFoundException(parentPath);

            if (folderNames is null || folderNames.Length == 0)
                throw new ArgumentException("Folder list is empty", nameof(folderNames));

            var watcher = new FileSystemWatcher(Path.GetFullPath(parentPath))
            {
                NotifyFilter = NotifyFilters.DirectoryName,
                IncludeSubdirectories = false
            };
            watcher.Created += OnFolderChanged;
            watcher.Deleted += OnFolderChanged;
            watcher.Renamed += OnFolderChanged;
            watcher.Error += OnError;
            _watcher = watcher;

            try
            {
                watcher.EnableRaisingEvents = true;
                _folderStates = folderNames
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(name => name, name => FolderExists(watcher, name), StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                _watcher = null;
                watcher.Dispose();
                throw;
            }
        }
    }

    public void Stop()
    {
        FileSystemWatcher? watcher;
        lock (_stateLock)
        {
            watcher = _watcher;
            _watcher = null;
        }

        if (watcher is null)
            return;

        watcher.Created -= OnFolderChanged;
        watcher.Deleted -= OnFolderChanged;
        watcher.Renamed -= OnFolderChanged;
        watcher.Error -= OnError;
        watcher.Dispose();
    }

    private void OnFolderChanged(object sender, FileSystemEventArgs e)
    {
        var changes = new List<(string Name, bool Exists)>();
        lock (_stateLock)
        {
            if (!ReferenceEquals(sender, _watcher))
                return;

            if (e is RenamedEventArgs rename && !StringComparer.OrdinalIgnoreCase.Equals(rename.OldName, rename.Name))
                UpdateFolderState(rename.OldName, false, changes);

            UpdateFolderState(e.Name, e.ChangeType != WatcherChangeTypes.Deleted, changes);
        }

        PublishChanges(sender, changes);
    }

    private void OnError(object sender, ErrorEventArgs e)
    {
        var changes = new List<(string Name, bool Exists)>();
        lock (_stateLock)
        {
            if (_watcher is not { } watcher || !ReferenceEquals(sender, watcher))
                return;

            foreach (var name in _folderStates.Keys)
                UpdateFolderState(name, FolderExists(watcher, name), changes);
        }

        logger.LogWarning(e.GetException(), "Unable to watch installation folders. Rescanned their current state.");
        PublishChanges(sender, changes);
    }

    private static bool FolderExists(FileSystemWatcher watcher, string name) =>
        Directory.Exists(Path.Combine(watcher.Path, name));

    private void UpdateFolderState(string? name, bool exists, List<(string Name, bool Exists)> changes)
    {
        if (name is null || !_folderStates.TryGetValue(name, out var previous) || previous == exists)
            return;

        _folderStates[name] = exists;
        changes.Add((name, exists));
    }

    private void PublishChanges(object sender, List<(string Name, bool Exists)> changes)
    {
        foreach (var (name, exists) in changes)
        {
            var handlers = exists ? FolderAppeared : FolderDisappeared;
            if (handlers is null)
                continue;

            foreach (EventHandler<string> handler in handlers.GetInvocationList())
            {
                if (!ReferenceEquals(sender, _watcher))
                    return;

                handler(this, name);
            }
        }
    }

    public void Dispose() => Stop();
}
