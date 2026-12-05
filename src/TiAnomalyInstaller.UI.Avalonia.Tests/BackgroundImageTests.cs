using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using FluentAvalonia.UI.Controls;
using Microsoft.Extensions.DependencyInjection;
using RichardSzalay.MockHttp;
using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.UI.Avalonia.UI.Pages;
using TiAnomalyInstaller.UI.Avalonia.UI.Windows.Main;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Pages;

namespace TiAnomalyInstaller.UI.Avalonia.Tests;

[Collection("Avalonia Headless")]
[Trait("Category", "Headless")]
public sealed class BackgroundImageTests(HeadlessFixture headless) : IDisposable
{
    private const string ImageUrl = "https://example.test/background.png";
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAIAAAADCAIAAAA2iEnWAAAAD0lEQVR4nGP4zwCCDCgUAGKyCPistXjMAAAAAElFTkSuQmCC";
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("installer-background-");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ConfiguredImageAppearsInWindowOnInitialAndRepeatLaunch(bool saved) => headless.RunAsync(async () =>
    {
        using var handler = ProfileHttp();
        handler.Expect(ImageUrl).Respond(new ByteArrayContent(Convert.FromBase64String(Png)));
        using var client = handler.ToHttpClient();
        using var provider = ProfileTestData.Configure(_root, client).BuildServiceProvider();
        await ShowProfileAsync(provider, saved, (image, fallback) =>
        {
            Assert.NotSame(fallback, image.Source);
            Assert.Equal(new PixelSize(2, 3), Assert.IsType<Bitmap>(image.Source).PixelSize);
            handler.VerifyNoOutstandingExpectation();
        });
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task BadImageLeavesFallbackAndProfileStillOpens(bool httpError) => headless.RunAsync(async () =>
    {
        using var handler = ProfileHttp();
        var imageRequest = handler.Expect(ImageUrl);
        if (httpError)
            imageRequest.Respond(HttpStatusCode.NotFound);
        else
            imageRequest.Respond("image/png", "invalid PNG bytes");
        using var client = handler.ToHttpClient();
        using var provider = ProfileTestData.Configure(_root, client).BuildServiceProvider();
        await ShowProfileAsync(provider, saved: false, (image, fallback) =>
        {
            Assert.Same(fallback, image.Source);
            handler.VerifyNoOutstandingExpectation();
        });
    });

    private static MockHttpMessageHandler ProfileHttp()
    {
        var handler = new MockHttpMessageHandler();
        handler.Expect(ProfileTestData.Url).Respond("application/yaml", ProfileTestData.Yaml(ImageUrl));
        return handler;
    }

    private static async Task ShowProfileAsync(ServiceProvider provider, bool saved, Action<Image, Bitmap> assertImage)
    {
        var storage = provider.GetRequiredService<IStorageService>();
        if (saved)
            storage.ApplyAndSave(new Dictionary<StorageServiceKey, object?> { [StorageServiceKey.ProfileUrl] = ProfileTestData.Url });

        var window = provider.GetRequiredService<MainWindow>();
        var frame = window.FindControl<FAFrame>("MainFrame")!;
        var image = Assert.Single(Assert.IsType<Grid>(window.Content).Children.OfType<Image>());
        var fallback = Assert.IsType<Bitmap>(image.Source);
        var initShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var mainShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        frame.Navigated += (_, _) =>
        {
            if (frame.Content is InitPage)
                initShown.TrySetResult();
            if (frame.Content is MainPage)
                mainShown.TrySetResult();
        };
        window.Closed += (_, _) => closed.TrySetResult();

        window.Show();
        try
        {
            if (!saved)
            {
                await initShown.Task.WaitAsync(TimeSpan.FromSeconds(5));
                var viewModel = provider.GetRequiredService<InitPageViewModel>();
                viewModel.Url = ProfileTestData.Url;
                await viewModel.TapOnNextButtonCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));
            }

            await mainShown.Task.WaitAsync(TimeSpan.FromSeconds(5));
            assertImage(image, fallback);
        }
        finally
        {
            window.Close();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    public void Dispose() => _root.Delete(recursive: true);
}
