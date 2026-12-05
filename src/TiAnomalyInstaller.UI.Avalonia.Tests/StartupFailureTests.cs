using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.UI.Avalonia.UI.Windows.Main;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Windows;

namespace TiAnomalyInstaller.UI.Avalonia.Tests;

[Collection("Avalonia Headless")]
public sealed class StartupFailureTests(HeadlessFixture headless) : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("installer-startup-failure-");

    [Fact]
    public Task CorruptStorageStartupCanShowAnErrorWithoutChangingEitherFile() => headless.RunAsync(async () =>
    {
        var paths = new InstallationPaths(_root.FullName);
        Directory.CreateDirectory(paths.Storage);
        File.WriteAllText(paths.StorageFile, "broken primary");
        File.WriteAllText(paths.StorageFile + ".bak", "broken backup");
        using var host = new HostBuilder().ConfigureServices(services => Program.ConfigureServices(services, _root.FullName)).Build();
        var error = await Program.TryStartHostAsync(host);
        Assert.NotNull(error);
        var viewModel = new StartupErrorViewModel(error, paths);
        var window = new StartupErrorWindow(viewModel);
        window.Show();
        try
        {
            var message = window.FindControl<TextBlock>("ErrorMessage")!;
            Assert.Contains(paths.StorageFile, message.Text);
            Assert.Contains(paths.StorageFile + ".bak", message.Text);
        }
        finally { window.Close(); }
        Assert.Equal("broken primary", File.ReadAllText(paths.StorageFile));
        Assert.Equal("broken backup", File.ReadAllText(paths.StorageFile + ".bak"));
    });

    public void Dispose() => _root.Delete(recursive: true);
}
