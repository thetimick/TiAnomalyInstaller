using System;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using TiAnomalyInstaller.UI.Avalonia.UI.Windows.Main;
using TiAnomalyInstaller.UI.Avalonia.ViewModels.Windows;

namespace TiAnomalyInstaller.UI.Avalonia;

public class App : Application
{
    private readonly IServiceProvider? _services;
    private readonly StartupErrorViewModel? _startupError;

    public App() { }

    public App(IServiceProvider services)
    {
        _services = services;
    }

    public App(StartupErrorViewModel startupError) => _startupError = startupError;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (_startupError is not null)
                desktop.MainWindow = new StartupErrorWindow(_startupError);
            else if (_services is not null)
                desktop.MainWindow = _services.GetRequiredService<MainWindow>();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
