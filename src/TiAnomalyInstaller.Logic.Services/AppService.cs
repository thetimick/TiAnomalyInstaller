// ⠀
// AppService.cs
// TiAnomalyInstaller.Logic.Services
// 
// Created by the_timick on 07.01.2026.
// ⠀

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TiAnomalyInstaller.Logic.Services;

public class AppService(
    IStorageService storageService,
    ILogger<AppService> logger
): IHostedService {
    public Task StartAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
    
    public Task StopAsync(CancellationToken cancellationToken)
    {
        try { storageService.Save(); }
        catch (Exception ex) { logger.LogError(ex, "Could not save installer storage during shutdown"); throw; }
        return Task.CompletedTask;
    }
}
