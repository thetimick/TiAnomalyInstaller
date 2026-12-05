using System.Reflection;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using TiAnomalyInstaller.Logic.Services.Tests.Helpers;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public sealed class WatcherServiceTests
{
    [Theory]
    [InlineData(WatcherChangeTypes.Created, "OnCreated")]
    [InlineData(WatcherChangeTypes.Deleted, "OnDeleted")]
    public void IgnoresUntrackedFolderEvents(WatcherChangeTypes change, string handler)
    {
        using var root = new TemporaryDirectory();
        using var service = Start(root, "Vanilla", "Organizer");
        var watcher = PauseNativeEvents(service);
        var notifications = new List<string>();
        service.FolderAppeared += (_, name) => notifications.Add(name);
        service.FolderDisappeared += (_, name) => notifications.Add(name);

        Raise(watcher, handler, new FileSystemEventArgs(change, root.Path, "Other"));

        service.FolderStates.Keys.Should().BeEquivalentTo(["Vanilla", "Organizer"]);
        notifications.Should().BeEmpty();
    }

    [Fact]
    public void CaseOnlyRenameKeepsTrackedFolderPresent()
    {
        using var root = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(root.Path, "Vanilla"));
        using var service = Start(root, "Vanilla");
        var watcher = PauseNativeEvents(service);
        var notifications = new List<string>();
        service.FolderAppeared += (_, name) => notifications.Add(name);
        service.FolderDisappeared += (_, name) => notifications.Add(name);

        Raise(watcher, "OnRenamed", new RenamedEventArgs(WatcherChangeTypes.Renamed, root.Path, "VANILLA", "Vanilla"));

        service.FolderStates.Should().ContainSingle().Which.Value.Should().BeTrue();
        notifications.Should().BeEmpty();
    }

    [Fact]
    public void ErrorRescansTrackedFoldersBeforePublishingChanges()
    {
        using var root = new TemporaryDirectory();
        var vanilla = Directory.CreateDirectory(Path.Combine(root.Path, "Vanilla"));
        using var service = Start(root, "Vanilla", "Organizer");
        var watcher = PauseNativeEvents(service);
        var notifications = new List<(string, bool, bool)>();
        service.FolderAppeared += (_, name) => Record(name);
        service.FolderDisappeared += (_, name) => Record(name);
        vanilla.Delete();
        Directory.CreateDirectory(Path.Combine(root.Path, "Organizer"));
        Directory.CreateDirectory(Path.Combine(root.Path, "Other"));

        Raise(watcher, "OnError", new ErrorEventArgs(new InternalBufferOverflowException()));

        service.FolderStates.Keys.Should().BeEquivalentTo(["Vanilla", "Organizer"]);
        notifications.Should().BeEquivalentTo([("Vanilla", false, true), ("Organizer", false, true)]);

        void Record(string name)
        {
            var snapshot = service.FolderStates;
            notifications.Add((name, snapshot["Vanilla"], snapshot["Organizer"]));
        }
    }

    [Fact]
    public async Task EarlierSnapshotStaysStableWhileEventsChangeTrackedStates()
    {
        using var root = new TemporaryDirectory();
        using var service = Start(root, "Vanilla", "Organizer");
        var watcher = PauseNativeEvents(service);
        var original = service.FolderStates;

        var reading = Task.Run(() =>
        {
            for (var i = 0; i < 500; i++)
                service.FolderStates.ToArray().Should().HaveCount(2);
        });
        for (var i = 0; i < 500; i++)
        {
            Raise(watcher, "OnCreated", new FileSystemEventArgs(WatcherChangeTypes.Created, root.Path, "Organizer"));
            Raise(watcher, "OnDeleted", new FileSystemEventArgs(WatcherChangeTypes.Deleted, root.Path, "Organizer"));
        }
        Raise(watcher, "OnCreated", new FileSystemEventArgs(WatcherChangeTypes.Created, root.Path, "Organizer"));
        await reading;

        original["Organizer"].Should().BeFalse();
        service.FolderStates["Organizer"].Should().BeTrue();
    }

    [Fact]
    public async Task TrackedRenamePublishesBothChangesWithConsistentSnapshot()
    {
        using var root = new TemporaryDirectory();
        var vanilla = Directory.CreateDirectory(Path.Combine(root.Path, "Vanilla"));
        using var service = Start(root, "Vanilla", "Organizer");
        var appeared = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var disappeared = new TaskCompletionSource<IReadOnlyDictionary<string, bool>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        service.FolderAppeared += (_, name) => appeared.TrySetResult(name);
        service.FolderDisappeared += (_, _) =>
        {
            // A read on another thread must finish while the callback is still on the stack.
            var read = Task.Run(() => service.FolderStates);
            try
            {
                disappeared.TrySetResult(read.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult());
            }
            catch (Exception ex)
            {
                disappeared.TrySetException(ex);
            }
        };

        vanilla.MoveTo(Path.Combine(root.Path, "Organizer"));

        var snapshot = await disappeared.Task.WaitAsync(TimeSpan.FromSeconds(5));
        snapshot["Vanilla"].Should().BeFalse();
        snapshot["Organizer"].Should().BeTrue();
        (await appeared.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be("Organizer");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StopAndDisposeSuppressRemainingNotifications(bool dispose)
    {
        using var root = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(root.Path, "Vanilla"));
        using var service = Start(root, "Vanilla", "Organizer");
        var watcher = PauseNativeEvents(service);
        var notifications = new List<string>();
        service.FolderDisappeared += (_, name) =>
        {
            notifications.Add(name);
            if (dispose)
                service.Dispose();
            else
                service.Stop();
        };
        service.FolderDisappeared += (_, name) => notifications.Add(name);
        service.FolderAppeared += (_, name) => notifications.Add(name);

        Raise(watcher, "OnRenamed", new RenamedEventArgs(WatcherChangeTypes.Renamed, root.Path, "Organizer", "Vanilla"));
        Raise(watcher, "OnCreated", new FileSystemEventArgs(WatcherChangeTypes.Created, root.Path, "Vanilla"));

        notifications.Should().Equal("Vanilla");
    }

    private static WatcherService Start(TemporaryDirectory root, params string[] folderNames)
    {
        var service = new WatcherService(NullLogger<WatcherService>.Instance);
        service.Start(root.Path, folderNames);
        return service;
    }

    private static FileSystemWatcher PauseNativeEvents(WatcherService service)
    {
        var field = typeof(WatcherService).GetField("_watcher", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var watcher = (FileSystemWatcher)field.GetValue(service)!;
        watcher.EnableRaisingEvents = false;
        return watcher;
    }

    private static void Raise(FileSystemWatcher watcher, string handler, EventArgs args) =>
        typeof(FileSystemWatcher).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(watcher, [args]);
}
