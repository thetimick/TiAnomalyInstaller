using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using TiAnomalyInstaller.UI.Avalonia.Services;

namespace TiAnomalyInstaller.UI.Avalonia.Tests;

public class HttpClientRegistrationTests
{
    [Fact]
    public void ActualDefaultClientHasFiveSecondTimeout()
    {
        using var provider = HttpClientRegistration.AddInstallerHttpClients(new ServiceCollection()).BuildServiceProvider();
        using var client = provider.GetRequiredService<HttpClient>();
        client.Timeout.Should().Be(TimeSpan.FromSeconds(5));
    }
}
