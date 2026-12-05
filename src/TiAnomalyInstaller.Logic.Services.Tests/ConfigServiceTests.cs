// ⠀
// ConfigServiceTests.cs
// TiAnomalyInstaller.Logic.Services.Tests
// 
// Created by the_timick on 01.02.2026.
// ⠀

using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using RichardSzalay.MockHttp;
using TiAnomalyInstaller.Logic.Services.Entities;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using TiAnomalyInstaller.Logic.Services.Paths;
using TiAnomalyInstaller.Logic.Services.Validation;

namespace TiAnomalyInstaller.Logic.Services.Tests;

public class ConfigServiceTests
{
    private readonly ILogger<ConfigService> _logger = Substitute.For<ILogger<ConfigService>>();
    private readonly RemoteConfigEntity _mockRemoteConfigEntity = RemoteConfigValidatorTests.Valid();

    [Fact]
    public async Task Obtain()
    {
        const string url = "https://google.com";
        var yaml = new SerializerBuilder()
            .WithNamingConvention(UnderscoredNamingConvention.Instance)
            .Build()
            .Serialize(_mockRemoteConfigEntity);
        
        var handler = new MockHttpMessageHandler();
        var request = handler.When(url).Respond("application/json", yaml);
        var client = handler.ToHttpClient();
        var service = Create(client);
        
        (await service.ObtainRemoteConfigAsync(url, false)).Should()
            .BeEquivalentTo(_mockRemoteConfigEntity);
        (await service.ObtainRemoteConfigAsync(url, false)).Should()
            .BeEquivalentTo(_mockRemoteConfigEntity);
        (await service.ObtainRemoteConfigAsync(url, true)).Should()
            .BeEquivalentTo(_mockRemoteConfigEntity);
        
        handler.GetMatchCount(request).Should()
            .Be(2);
    }

    [Fact]
    public async Task InvalidRefreshPreservesCacheAndNewUrlDoesNotReuseIt()
    {
        using var handler = new MockHttpMessageHandler();
        var yaml = new SerializerBuilder().WithNamingConvention(UnderscoredNamingConvention.Instance).Build().Serialize(_mockRemoteConfigEntity);
        handler.When("https://example.test/a").Respond("text/yaml", yaml);
        handler.When("https://example.test/b").Respond("text/yaml", "{}");
        var service = Create(handler.ToHttpClient());
        var previous = await service.ObtainRemoteConfigAsync("https://example.test/a", false);
        Func<Task> refresh = () => service.ObtainRemoteConfigAsync("https://example.test/b", false);
        await refresh.Should().ThrowAsync<InvalidDataException>();
        service.Cached.Should().BeSameAs(previous);
    }

    private ConfigService Create(HttpClient client) => new(client, _logger,
        new RemoteConfigValidator(new InstallationPathPolicy(new InstallationPaths(Path.GetTempPath()))));

    [Fact]
    public async Task ForcedInvalidResponseForSameUrlPreservesPreviousCache()
    {
        using var handler = new MockHttpMessageHandler();
        const string url = "https://example.test/config";
        var yaml = new SerializerBuilder().WithNamingConvention(UnderscoredNamingConvention.Instance).Build().Serialize(_mockRemoteConfigEntity);
        handler.Expect(url).Respond("text/yaml", yaml);
        handler.Expect(url).Respond("text/yaml", "{}");
        var service = Create(handler.ToHttpClient());
        var previous = await service.ObtainRemoteConfigAsync(url, false);
        Func<Task> refresh = () => service.ObtainRemoteConfigAsync(url, true);
        await refresh.Should().ThrowAsync<InvalidDataException>();
        service.Cached.Should().BeSameAs(previous);
        handler.VerifyNoOutstandingExpectation();
    }
}
