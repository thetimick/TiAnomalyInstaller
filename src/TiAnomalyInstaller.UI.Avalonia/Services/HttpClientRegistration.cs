using System;
using Microsoft.Extensions.DependencyInjection;

namespace TiAnomalyInstaller.UI.Avalonia.Services;

public static class HttpClientRegistration
{
    public static IServiceCollection AddInstallerHttpClients(IServiceCollection services)
    {
        services.AddHttpClient(Microsoft.Extensions.Options.Options.DefaultName,
            client => client.Timeout = TimeSpan.FromSeconds(5));
        return services;
    }
}
