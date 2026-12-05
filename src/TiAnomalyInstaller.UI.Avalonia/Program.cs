// ⠀
// Program.cs
// TiAnomalyInstaller.UI.Avalonia
// 
// Created by the_timick on 02.01.2026.
// 

using Avalonia;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using TiAnomalyInstaller.AppConstants;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Windows;

namespace TiAnomalyInstaller.UI.Avalonia;

public static partial class Program
{
    public static async Task<Exception?> TryStartHostAsync(IHost host, CancellationToken token = default)
    {
        try { await host.StartAsync(token).ConfigureAwait(false); return null; }
        catch (Exception ex) { return ex; }
    }
    [STAThread]
    public static int Main(string[] args)
    {
        var paths = new InstallationPaths(Environment.CurrentDirectory);
        var logFile = Path.Combine(paths.Storage, Constants.Files.LogName);
        new InstallationPathPolicy(paths).EnsureContained(paths.Storage, logFile);
        using var logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .WriteTo.File(logFile, outputTemplate: Constants.Utils.LogFileOutputTemplate)
            .CreateLogger();

        using var host = Host.CreateDefaultBuilder(args)
            .ConfigureHostConfiguration(configuration => configuration.SetBasePath(paths.Root))
            .ConfigureServices(services => ConfigureServices(services, paths.Root))
            .ConfigureLogging(logging => logging.AddSerilog(logger, dispose: false))
            .Build();

        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        try
        {
            var startupError = TryStartHostAsync(host).GetAwaiter().GetResult();
            if (startupError is not null)
            {
                logger.Error(startupError, "Unable to start the installer host");
                ConfigureAvalonia(AppBuilder.Configure(() => new App(new StartupErrorViewModel(startupError, paths))))
                    .StartWithClassicDesktopLifetime(args);
                return 1;
            }
            try
            {
                var builder = ConfigureAvalonia(AppBuilder.Configure(() => host.Services.GetRequiredService<App>()));
                #if DEBUG
                builder.AfterSetup(appBuilder => appBuilder.Instance?.AttachDeveloperTools());
                #endif
                return builder.StartWithClassicDesktopLifetime(args);
            }
            finally
            {
                host.StopAsync().GetAwaiter().GetResult();
            }
        }
        finally
        {
            AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        }

        void OnUnhandledException(object sender, UnhandledExceptionEventArgs args)
        {
            if (args.ExceptionObject is Exception exception)
                logger.Fatal(exception, "Unhandled application error");
        }
    }
    
    // ReSharper disable once UnusedMember.Global
    public static AppBuilder BuildAvaloniaApp() => ConfigureAvalonia(AppBuilder.Configure<App>());
    
    private static AppBuilder ConfigureAvalonia(AppBuilder builder) =>
        builder.UsePlatformDetect().LogToTrace();
}
