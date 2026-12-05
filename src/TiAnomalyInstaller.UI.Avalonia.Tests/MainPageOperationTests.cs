using System.Collections.Concurrent;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using MsBox.Avalonia.Enums;
using NSubstitute;
using TiAnomalyInstaller.AppConstants;
using TiAnomalyInstaller.AppConstants.Localization;
using TiAnomalyInstaller.Logic.Orchestrators;
using TiAnomalyInstaller.Logic.Orchestrators.Planning;
using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.Logic.Services.Entities;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Services;
using TiAnomalyInstaller.UI.Avalonia.Services;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages.MainPage;

namespace TiAnomalyInstaller.UI.Avalonia.Tests;

public sealed class MainPageOperationTests
{
    [Fact]
    public void EquivalentSemverBuildMetadataAllowsPlay()
    {
        var fixture = new Fixture();
        var vm = fixture.Load(installed: true, version: "1.2.0+local", latestVersion: "1.2.0+release");
        vm.ViewModelType.Should().Be(MainPageViewModel.MainPageViewModelType.PlayAvailable);
        vm.TapOnPlayButtonCommand.CanExecute(null).Should().BeTrue();
    }
    [Fact]
    public void InstallIsDisabledBeforeLoad()
    {
        var fixture = new Fixture();

        fixture.ViewModel.TapOnInstallButtonCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task InstallIsDisabledWhilePlayRuns()
    {
        var fixture = new Fixture();
        var vm = fixture.Load(installed: true);
        var playback = NewSignal();
        fixture.Play.StartAsync(Arg.Any<CancellationToken>()).Returns(playback.Task);

        var operation = vm.TapOnPlayButtonCommand.ExecuteAsync(null);

        operation.IsCompleted.Should().BeFalse();
        vm.TapOnInstallButtonCommand.CanExecute(null).Should().BeFalse();
        vm.TapOnDeleteMenuButtonCommand.CanExecute(MainPageViewModel.DeleteType.All).Should().BeFalse();
        await vm.TapOnInstallButtonCommand.ExecuteAsync(null);
        await vm.TapOnDeleteMenuButtonCommand.ExecuteAsync(MainPageViewModel.DeleteType.All);
        await fixture.Install.DidNotReceive().StartAsync(Arg.Any<CancellationToken>());
        await fixture.Dialogs.DidNotReceive().ShowQuestionAsync(Arg.Any<string>());
        await fixture.Cleanup.DidNotReceive().RemoveGameAsync(Arg.Any<CancellationToken>());
        await fixture.Cleanup.DidNotReceive().RemoveArchivesAsync(Arg.Any<CancellationToken>());

        playback.SetResult();
        await operation;
    }

    [Fact]
    public async Task DeleteIsDisabledDuringInstall()
    {
        var fixture = new Fixture();
        var vm = fixture.Load();
        var installation = NewSignal();
        fixture.Install.StartAsync(Arg.Any<CancellationToken>()).Returns(installation.Task);

        var operation = vm.TapOnInstallButtonCommand.ExecuteAsync(null);

        operation.IsCompleted.Should().BeFalse();
        vm.IsDeleteButtonEnabled.Should().BeFalse();
        vm.TapOnDeleteMenuButtonCommand.CanExecute(MainPageViewModel.DeleteType.All).Should().BeFalse();
        await vm.TapOnDeleteMenuButtonCommand.ExecuteAsync(MainPageViewModel.DeleteType.All);
        await fixture.Cleanup.DidNotReceive().RemoveGameAsync(Arg.Any<CancellationToken>());
        await fixture.Cleanup.DidNotReceive().RemoveArchivesAsync(Arg.Any<CancellationToken>());

        installation.SetResult();
        await operation;
    }

    [Fact]
    public async Task StateIsRecheckedAfterConfirmation()
    {
        var fixture = new Fixture();
        var vm = fixture.Load();
        var confirmation = new TaskCompletionSource<ButtonResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var installation = NewSignal();
        fixture.Dialogs.ShowQuestionAsync(Arg.Any<string>()).Returns(confirmation.Task);
        fixture.Install.StartAsync(Arg.Any<CancellationToken>()).Returns(installation.Task);

        var deletion = vm.TapOnDeleteMenuButtonCommand.ExecuteAsync(MainPageViewModel.DeleteType.All);
        var operation = vm.TapOnInstallButtonCommand.ExecuteAsync(null);
        confirmation.SetResult(ButtonResult.Yes);
        await deletion;

        await fixture.Cleanup.DidNotReceive().RemoveGameAsync(Arg.Any<CancellationToken>());
        await fixture.Cleanup.DidNotReceive().RemoveArchivesAsync(Arg.Any<CancellationToken>());
        vm.ViewModelType.Should().Be(MainPageViewModel.MainPageViewModelType.InProgress);

        installation.SetResult();
        await operation;
    }

    [Fact]
    public async Task WatcherCannotClearCancelling()
    {
        var fixture = new Fixture();
        var vm = fixture.Load();
        var installation = NewSignal();
        fixture.Install.StartAsync(Arg.Any<CancellationToken>()).Returns(installation.Task);

        var operation = vm.TapOnInstallButtonCommand.ExecuteAsync(null);
        await vm.TapOnCloseButtonCommand.ExecuteAsync(null);
        fixture.Watcher.FolderAppeared += Raise.Event<EventHandler<string>>(fixture.Watcher, Constants.Vanilla);

        vm.ViewModelType.Should().Be(MainPageViewModel.MainPageViewModelType.Cancelling);
        vm.MainProgressBarTitle.Should().Be(Strings.mw_progress_title_cancelling);
        vm.TapOnCloseButtonCommand.CanExecute(null).Should().BeFalse();

        installation.SetResult();
        await operation;
    }

    [Fact]
    public async Task CancellationKeepsOwnershipUntilFinally()
    {
        var fixture = new Fixture();
        var vm = fixture.Load();
        var installation = NewSignal();
        CancellationToken installToken = default;
        fixture.Install.StartAsync(Arg.Any<CancellationToken>()).Returns(call =>
        {
            installToken = call.Arg<CancellationToken>();
            return installation.Task;
        });

        var operation = vm.TapOnInstallButtonCommand.ExecuteAsync(null);
        await vm.TapOnCloseButtonCommand.ExecuteAsync(null);

        installToken.IsCancellationRequested.Should().BeTrue();
        vm.TapOnInstallButtonCommand.CanExecute(null).Should().BeFalse();
        await vm.TapOnInstallButtonCommand.ExecuteAsync(null);
        await vm.TapOnDeleteMenuButtonCommand.ExecuteAsync(MainPageViewModel.DeleteType.Game);
        await fixture.Install.Received(1).StartAsync(Arg.Any<CancellationToken>());
        await fixture.Cleanup.DidNotReceive().RemoveGameAsync(Arg.Any<CancellationToken>());

        installation.SetCanceled(installToken);
        await operation;

        vm.ViewModelType.Should().Be(MainPageViewModel.MainPageViewModelType.InstallAvailable);
        vm.TapOnInstallButtonCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task CleanupIOExceptionIsDisplayed()
    {
        var fixture = new Fixture();
        var vm = fixture.Load();
        var error = new IOException("Unable to remove a file.");
        fixture.Cleanup.RemoveGameAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException(error));

        await vm.TapOnDeleteMenuButtonCommand.ExecuteAsync(MainPageViewModel.DeleteType.All);

        await fixture.Dialogs.Received(1).ShowErrorAsync(error);
        await fixture.Cleanup.DidNotReceive().RemoveArchivesAsync(Arg.Any<CancellationToken>());
        vm.TapOnDeleteMenuButtonCommand.CanExecute(MainPageViewModel.DeleteType.All).Should().BeTrue();
    }

    [Fact]
    public void IncompleteInstallationDisablesPlayWithBothFoldersPresent()
    {
        var fixture = new Fixture();
        fixture.Installation = fixture.Installation with { IsIncomplete = true };

        var vm = fixture.Load(installed: true);

        vm.TapOnPlayButtonCommand.CanExecute(null).Should().BeFalse();
        vm.TapOnInstallButtonCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task CancelPlayDoesNotUnlockLiveProcess()
    {
        var fixture = new Fixture();
        var vm = fixture.Load(installed: true, version: "1.0.0", latestVersion: "1.0.0");
        fixture.Play.StartAsync(Arg.Any<CancellationToken>()).Returns(call =>
        {
            fixture.Playing.IsRunning.Returns(true);
            return Task.Delay(Timeout.InfiniteTimeSpan, call.Arg<CancellationToken>());
        });

        var operation = vm.TapOnPlayButtonCommand.ExecuteAsync(null);
        await vm.TapOnCloseButtonCommand.ExecuteAsync(null);
        await operation;
        fixture.Installation = fixture.Installation with { Version = "0.9" };
        fixture.Watcher.FolderAppeared += Raise.Event<EventHandler<string>>(fixture.Watcher, Constants.Organizer);

        vm.ViewModelType.Should().Be(MainPageViewModel.MainPageViewModelType.UpdateAvailable);
        vm.TapOnInstallButtonCommand.CanExecute(null).Should().BeFalse();
        vm.TapOnDeleteMenuButtonCommand.CanExecute(MainPageViewModel.DeleteType.All).Should().BeFalse();
        await vm.TapOnInstallButtonCommand.ExecuteAsync(null);
        await vm.TapOnDeleteMenuButtonCommand.ExecuteAsync(MainPageViewModel.DeleteType.All);
        await fixture.Install.DidNotReceive().StartAsync(Arg.Any<CancellationToken>());
        await fixture.Cleanup.DidNotReceive().RemoveGameAsync(Arg.Any<CancellationToken>());

        var installCommandChanges = 0;
        vm.TapOnInstallButtonCommand.CanExecuteChanged += (_, _) => ++installCommandChanges;
        fixture.Playing.IsRunning.Returns(false);
        fixture.Playing.StateChanged += Raise.Event<EventHandler>(fixture.Playing, EventArgs.Empty);

        installCommandChanges.Should().BeGreaterThan(0);
        vm.TapOnInstallButtonCommand.CanExecute(null).Should().BeTrue();
        vm.TapOnDeleteMenuButtonCommand.CanExecute(MainPageViewModel.DeleteType.All).Should().BeTrue();
    }

    [Fact]
    public async Task ProcessExitPostsDeleteCommandNotification()
    {
        var dispatcher = new QueuedDispatcher();
        var fixture = new Fixture(dispatcher);
        fixture.Playing.IsRunning.Returns(true);
        var vm = fixture.Load();
        var deleteButtonStates = new List<bool>();
        vm.TapOnDeleteMenuButtonCommand.CanExecuteChanged += (_, _) =>
            deleteButtonStates.Add(vm.TapOnDeleteMenuButtonCommand.CanExecute(MainPageViewModel.DeleteType.All));

        await Task.Run(() =>
        {
            fixture.Playing.IsRunning.Returns(false);
            fixture.Playing.StateChanged += Raise.Event<EventHandler>(fixture.Playing, EventArgs.Empty);
        });

        deleteButtonStates.Should().BeEmpty();
        dispatcher.RunNext();
        deleteButtonStates.Should().Equal(true);
    }

    private static TaskCompletionSource NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal sealed class Fixture
    {
        public IDialogService Dialogs { get; } = Substitute.For<IDialogService>();
        public IInstallationStateReader StateReader { get; } = Substitute.For<IInstallationStateReader>();
        public InstallationState Installation { get; set; } = new(null, false, false, false, false);
        public IConfigService Config { get; } = Substitute.For<IConfigService>();
        public IPlayingService Playing { get; } = Substitute.For<IPlayingService>();
        public IWatcherService Watcher { get; } = Substitute.For<IWatcherService>();
        public ICleanupService Cleanup { get; } = Substitute.For<ICleanupService>();
        public IPlayOrchestrator Play { get; } = Substitute.For<IPlayOrchestrator>();
        public IInstallOrchestrator Install { get; } = Substitute.For<IInstallOrchestrator>();
        public MainPageViewModel ViewModel { get; }

        public Fixture(IUiDispatcher? dispatcher = null)
        {
            var paths = new InstallationPaths(Environment.CurrentDirectory);
            ViewModel = new MainPageViewModel(
                Dialogs, StateReader, Config, Playing, Watcher, Cleanup, Substitute.For<ILinkService>(),
                Play, Install, paths, Substitute.For<IInstallationPathPolicy>(),
                dispatcher ?? new InlineDispatcher(), NullLogger<MainPageViewModel>.Instance);
            Dialogs.ShowQuestionAsync(Arg.Any<string>()).Returns(Task.FromResult(ButtonResult.Yes));
            StateReader.Read().Returns(_ => Installation);
        }

        public MainPageViewModel Load(bool installed = false, string version = "1.0.0", string latestVersion = "1.0.0")
        {
            Config.Cached.Returns(new RemoteConfigEntity
            {
                SchemaVersion = "1.0",
                Metadata = new() { Title = "Test installation", Profile = "Default", LatestVersion = latestVersion },
                Visual = new(),
                Size = new(),
                Archives = new()
            });
            Installation = Installation with
            {
                Version = installed ? version : null,
                HasVanilla = installed,
                HasOrganizer = installed,
                HasOrganizerExecutable = installed
            };
            ViewModel.Loaded();
            return ViewModel;
        }
    }

    private sealed class InlineDispatcher : IUiDispatcher
    {
        public void Post(Action action) => action();
    }

    private sealed class QueuedDispatcher : IUiDispatcher
    {
        private readonly ConcurrentQueue<Action> _actions = new();

        public void Post(Action action) => _actions.Enqueue(action);

        public void RunNext()
        {
            if (!_actions.TryDequeue(out var action))
                throw new InvalidOperationException("No callback was posted.");
            action();
        }
    }
}
