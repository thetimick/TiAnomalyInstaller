using System.Net;
using Avalonia.Controls;
using FluentAvalonia.UI.Controls;
using Microsoft.Extensions.DependencyInjection;
using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.UI.Avalonia.UI.Pages;
using TiAnomalyInstaller.UI.Avalonia.UI.Windows.Main;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages;

namespace TiAnomalyInstaller.UI.Avalonia.Tests;

[Collection("Avalonia Headless")]
public sealed class InitPageViewModelTests(HeadlessFixture headless) : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("installer-init-");

    [Fact]
    public Task EditingUrlDuringRequestDoesNotChangeTheSavedProfile() => headless.RunAsync(async () =>
    {
        using var handler = new PendingProfileResponse();
        using var client = new HttpClient(handler);
        using var provider = ProfileTestData.Configure(_root, client).BuildServiceProvider();
        var viewModel = provider.GetRequiredService<InitPageViewModel>();
        viewModel.Url = ProfileTestData.Url;
        var submit = viewModel.TapOnNextButtonCommand.ExecuteAsync(null);
        try
        {
            await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            viewModel.Url = "https://example.test/second.yml";
        }
        finally
        {
            handler.Release.TrySetResult();
            await submit.WaitAsync(TimeSpan.FromSeconds(5));
        }

        Assert.Equal(ProfileTestData.Url,
            provider.GetRequiredService<IStorageService>().GetString(StorageServiceKey.ProfileUrl));
    });

    [Fact]
    public Task ClosingDuringFirstInputCancelsAndAwaitsTheRequest() => headless.RunAsync(async () =>
    {
        using var handler = new PendingProfileResponse();
        using var client = new HttpClient(handler);
        using var provider = ProfileTestData.Configure(_root, client).BuildServiceProvider();
        var window = provider.GetRequiredService<MainWindow>();
        var frame = window.FindControl<FAFrame>("MainFrame")!;
        var viewModel = provider.GetRequiredService<InitPageViewModel>();
        var initShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lateChanges = 0;
        frame.Navigated += (_, _) =>
        {
            if (frame.Content is InitPage)
                initShown.TrySetResult();
        };
        window.Closed += (_, _) => closed.TrySetResult();
        viewModel.PropertyChanged += (_, _) =>
        {
            if (closed.Task.IsCompleted)
                lateChanges++;
        };
        window.Show();
        try
        {
            await initShown.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var init = Assert.IsType<InitPage>(frame.Content);
            var form = Assert.Single(Assert.IsType<Panel>(init.Content).Children.OfType<StackPanel>());
            var textBox = Assert.Single(form.Children.OfType<TextBox>());
            viewModel.Url = ProfileTestData.Url;
            var submit = viewModel.TapOnNextButtonCommand.ExecuteAsync(null);
            var token = await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var inputDisabledWhileBusy = !textBox.IsEnabled;
            var submitDisabledWhileBusy = !viewModel.TapOnNextButtonCommand.CanExecute(null);

            window.Close();
            Assert.True(token.IsCancellationRequested);
            Assert.False(closed.Task.IsCompleted);
            Assert.False(submit.IsCompleted);
            Assert.True(inputDisabledWhileBusy);
            Assert.True(submitDisabledWhileBusy);
            handler.Release.TrySetResult();
            await submit.WaitAsync(TimeSpan.FromSeconds(5));
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.IsType<InitPage>(frame.Content);
            Assert.Null(provider.GetRequiredService<IStorageService>().GetString(StorageServiceKey.ProfileUrl));
            Assert.Equal(0, lateChanges);
        }
        finally
        {
            handler.Release.TrySetResult();
            if (!closed.Task.IsCompleted)
                window.Close();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
    });

    public void Dispose() => _root.Delete(recursive: true);

    private sealed class PendingProfileResponse : HttpMessageHandler
    {
        public readonly TaskCompletionSource<CancellationToken> Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal(new Uri(ProfileTestData.Url), request.RequestUri);
            Started.TrySetResult(token);
            await Release.Task;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ProfileTestData.Yaml()) };
        }
    }
}
