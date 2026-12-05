using FluentAssertions;
using NSubstitute;
using TiAnomalyInstaller.AppConstants;
using TiAnomalyInstaller.AppConstants.Localization;
using TiAnomalyInstaller.UI.Avalonia.Services;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages.MainPage;

namespace TiAnomalyInstaller.UI.Avalonia.Tests;

public sealed class MainPageWatcherTests
{
    [Fact]
    public void IgnoresUnrelatedFolderChanges()
    {
        var dispatcher = new QueuedDispatcher();
        var fixture = new MainPageOperationTests.Fixture(dispatcher);
        fixture.Load();

        fixture.Watcher.FolderAppeared += Raise.Event<EventHandler<string>>(fixture.Watcher, "Other");
        fixture.Watcher.FolderDisappeared += Raise.Event<EventHandler<string>>(fixture.Watcher, "Other");

        dispatcher.Pending.Should().BeEmpty();
    }

    [Fact]
    public void RepeatedLoadSubscribesToFolderChangesOnce()
    {
        var dispatcher = new QueuedDispatcher();
        var fixture = new MainPageOperationTests.Fixture(dispatcher);
        var vm = fixture.Load();
        vm.Loaded();

        fixture.Watcher.FolderAppeared += Raise.Event<EventHandler<string>>(fixture.Watcher, Constants.Vanilla);
        fixture.Watcher.FolderDisappeared += Raise.Event<EventHandler<string>>(fixture.Watcher, Constants.Organizer);

        dispatcher.Pending.Should().HaveCount(2);
    }

    [Fact]
    public void TrackedFolderChangesReadCurrentInstallationOnUiDispatcher()
    {
        var dispatcher = new QueuedDispatcher();
        var fixture = new MainPageOperationTests.Fixture(dispatcher);
        var vm = fixture.Load(installed: true, version: "1.0.0", latestVersion: "1.1.0");
        fixture.StateReader.ClearReceivedCalls();

        fixture.Watcher.FolderDisappeared += Raise.Event<EventHandler<string>>(fixture.Watcher, "VANILLA");
        fixture.StateReader.DidNotReceive().Read();
        fixture.Installation = fixture.Installation with { Version = "0.9.0" };
        dispatcher.Pending.Dequeue()();

        fixture.StateReader.Received(1).Read();
        vm.ViewModelType.Should().Be(MainPageViewModel.MainPageViewModelType.UpdateAvailable);
        vm.MainProgressBarTitle.Should().Be(string.Format(Strings.mw_progress_title_update_available, "0.9.0", "1.1.0"));
    }

    [Fact]
    public void MissingOrganizerExecutableBlocksPlayWithBothFoldersPresent()
    {
        var fixture = new MainPageOperationTests.Fixture();
        var vm = fixture.Load(installed: true);
        fixture.Installation = fixture.Installation with { HasOrganizerExecutable = false };

        fixture.Watcher.FolderAppeared += Raise.Event<EventHandler<string>>(fixture.Watcher, Constants.Organizer);

        vm.ViewModelType.Should().Be(MainPageViewModel.MainPageViewModelType.InstallAvailable);
        vm.TapOnPlayButtonCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task StateReadErrorDisablesPlayUntilNextSuccessfulRefresh()
    {
        var fixture = new MainPageOperationTests.Fixture();
        var vm = fixture.Load(installed: true);
        var error = new IOException("Unable to read installation state.");
        fixture.StateReader.Read().Returns(_ => throw error, _ => fixture.Installation);

        fixture.Watcher.FolderAppeared += Raise.Event<EventHandler<string>>(fixture.Watcher, Constants.Organizer);

        await fixture.Dialogs.Received(1).ShowErrorAsync(error);
        vm.TapOnPlayButtonCommand.CanExecute(null).Should().BeFalse();

        fixture.Watcher.FolderAppeared += Raise.Event<EventHandler<string>>(fixture.Watcher, Constants.Organizer);

        vm.TapOnPlayButtonCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void UnloadUnsubscribesAndQueuedNotificationCannotRefreshNextLoad()
    {
        var dispatcher = new QueuedDispatcher();
        var fixture = new MainPageOperationTests.Fixture(dispatcher);
        var vm = fixture.Load();
        fixture.Watcher.FolderAppeared += Raise.Event<EventHandler<string>>(fixture.Watcher, Constants.Vanilla);

        vm.Unloaded();
        fixture.Watcher.FolderDisappeared += Raise.Event<EventHandler<string>>(fixture.Watcher, Constants.Organizer);
        dispatcher.Pending.Should().ContainSingle();
        fixture.Watcher.Received(1).Stop();

        vm.Loaded();
        var notifications = 0;
        vm.TapOnInstallButtonCommand.CanExecuteChanged += (_, _) => ++notifications;
        dispatcher.Pending.Dequeue()();

        notifications.Should().Be(0);
    }

    [Fact]
    public async Task WatcherCannotClearInstallationInProgress()
    {
        var fixture = new MainPageOperationTests.Fixture();
        var vm = fixture.Load();
        var installing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Install.StartAsync(Arg.Any<CancellationToken>()).Returns(installing.Task);
        var operation = vm.TapOnInstallButtonCommand.ExecuteAsync(null);

        fixture.Watcher.FolderAppeared += Raise.Event<EventHandler<string>>(fixture.Watcher, Constants.Organizer);

        vm.ViewModelType.Should().Be(MainPageViewModel.MainPageViewModelType.InProgress);
        installing.SetResult();
        await operation;
    }

    private sealed class QueuedDispatcher : IUiDispatcher
    {
        public Queue<Action> Pending { get; } = new();

        public void Post(Action action) => Pending.Enqueue(action);
    }
}
