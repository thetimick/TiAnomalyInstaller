// ⠀
// ConfigService.cs
// TiAnomalyInstaller.Logic.Services
// 
// Created by the_timick on 17.01.2026.
// ⠀

using Microsoft.Extensions.Logging;
using TiAnomalyInstaller.Logic.Services.Entities;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using TiAnomalyInstaller.Logic.Services.Validation;

namespace TiAnomalyInstaller.Logic.Services;

public interface IConfigService
{
    public RemoteConfigEntity? Cached { get; }
    public Task<RemoteConfigEntity> ObtainRemoteConfigAsync(string url, bool force, CancellationToken token = default);
    public Task<RemoteConfigEntity> ActivateRemoteConfigAsync(string url, Action<string> saveProfileUrl, CancellationToken token);
}

public class ConfigService(
    HttpClient client, 
    ILogger<ConfigService> logger,
    IRemoteConfigValidator validator
 ): IConfigService {
    public RemoteConfigEntity? Cached { get; private set; }
    private string? _cachedUrl;
    private readonly SemaphoreSlim _gate = new(1, 1);
    
    public Task<RemoteConfigEntity> ObtainRemoteConfigAsync(string url, bool force, CancellationToken token = default) =>
        LoadRemoteConfigAsync(url, force, null, token);

    public Task<RemoteConfigEntity> ActivateRemoteConfigAsync(string url, Action<string> saveProfileUrl, CancellationToken token) =>
        LoadRemoteConfigAsync(url, true, saveProfileUrl, token);

    private async Task<RemoteConfigEntity> LoadRemoteConfigAsync(
        string url, bool force, Action<string>? saveProfileUrl, CancellationToken token)
    {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            token.ThrowIfCancellationRequested();
            if (Cached != null && _cachedUrl == url && !force)
                return Cached;
            var content = await client.GetStringAsync(url, token).ConfigureAwait(false);
            RemoteConfigEntity candidate;
            try
            {
                candidate = new DeserializerBuilder()
                .WithNamingConvention(UnderscoredNamingConvention.Instance)
                .Build()
                .Deserialize<RemoteConfigEntity>(content);
            }
            catch (YamlDotNet.Core.YamlException ex)
            {
                throw new InvalidDataException("Invalid installation profile YAML.", ex);
            }
            validator.Validate(candidate);
            token.ThrowIfCancellationRequested();
            saveProfileUrl?.Invoke(url);
            _cachedUrl = url;
            Cached = candidate;
            return candidate;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "Profile request failed");
            throw;
        }
        finally { _gate.Release(); }
    }
}
