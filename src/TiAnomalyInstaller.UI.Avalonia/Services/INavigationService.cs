// ⠀
// INavigationService.cs
// TiAnomalyInstaller.UI.Avalonia
// 
// Created by the_timick on 08.02.2026.
// ⠀

using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TiAnomalyInstaller.UI.Avalonia.Components;
using TiAnomalyInstaller.UI.Avalonia.UI.Pages;

namespace TiAnomalyInstaller.UI.Avalonia.Services;

public interface INavigationService
{
    void Setup(FAFrame frame);
    Task RouteTo(Enums.PageType page, CancellationToken token = default);
}

public class NavigationService(
    IFANavigationPageFactory factory,
    ILogger<NavigationService> logger
): INavigationService {
    private FAFrame? _frame;
    private Enums.PageType? _currentPage;
    
    public void Setup(FAFrame frame)
    {
        if (ReferenceEquals(_frame, frame))
            return;

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Setup Frame on NavigationService");
        
        _frame = frame;
        _currentPage = null;
        _frame.NavigationPageFactory = factory;
    }

    public async Task RouteTo(Enums.PageType page, CancellationToken token = default)
    {
        await Dispatcher.UIThread.InvokeAsync(() => {
            token.ThrowIfCancellationRequested();
            if (_currentPage == page || _frame is not { } frame)
                return;

            if (logger.IsEnabled(LogLevel.Information))
                logger.LogInformation("Route from {old} to {new}", _currentPage, page);

            if (frame.NavigateFromObject(page))
                _currentPage = page;
        }, DispatcherPriority.Normal, token);
    }
}

public class NavigationPageFactory(IServiceProvider provider): IFANavigationPageFactory
{
    public Control GetPage(Type srcType)
    {
        throw new NotImplementedException();
    }
    
    public Control GetPageFromObject(object target)
    {
        if (target is not Enums.PageType type)
            throw new ArgumentException(null, nameof(target));
        return type switch {
            Enums.PageType.Init => provider.GetRequiredService<InitPage>(),
            Enums.PageType.Loading => provider.GetRequiredService<LoadingPage>(),
            Enums.PageType.Main => provider.GetRequiredService<MainPage>(),
            _ => throw new ArgumentOutOfRangeException(nameof(target))
        };
    }
}
