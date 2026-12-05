using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TiAnomalyInstaller.Logic.Services;
using TiAnomalyInstaller.UI.Avalonia.Components;

namespace TiAnomalyInstaller.UI.Avalonia.Services;

public interface IProfileActivationService
{
    Task ActivateAsync(string url, CancellationToken token);
}

public sealed class ProfileActivationService(
    IConfigService configService,
    IStorageService storageService,
    ProfileBackground background,
    INavigationService navigationService) : IProfileActivationService, IDisposable
{
    private readonly SemaphoreSlim _activationGate = new(1, 1);

    public async Task ActivateAsync(string url, CancellationToken token)
    {
        await _activationGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var config = await configService.ActivateRemoteConfigAsync(url, SaveProfileUrl, token).ConfigureAwait(false);
            await background.ApplyAsync(config.Visual.BackgroundImage, token).ConfigureAwait(false);
            await navigationService.RouteTo(Enums.PageType.Main, token).ConfigureAwait(false);
        }
        finally
        {
            _activationGate.Release();
        }
    }

    private void SaveProfileUrl(string url)
    {
        var previousUrl = storageService.GetString(StorageServiceKey.ProfileUrl);
        var changes = new Dictionary<StorageServiceKey, object?> { [StorageServiceKey.ProfileUrl] = url };
        if (!string.Equals(previousUrl, url, StringComparison.Ordinal) && storageService.GetString(StorageServiceKey.Version) is not null)
        {
            changes[StorageServiceKey.InstallationIncomplete] = true;
            changes[StorageServiceKey.InstalledProfileUrl] = storageService.GetString(StorageServiceKey.InstalledProfileUrl) ?? previousUrl ?? string.Empty;
        }
        storageService.ApplyAndSave(changes);
    }

    public void Dispose() => _activationGate.Dispose();
}
