using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using TiAnomalyInstaller.UI.Avalonia.Resources;

namespace TiAnomalyInstaller.UI.Avalonia.Services;

public sealed class ProfileBackground(HttpClient client, ILogger<ProfileBackground> logger) : IDisposable
{
    private Bitmap? _fallback;
    private Bitmap? _custom;
    private bool _disposed;

    public event Action<IImage>? ImageChanged;

    public IImage Image
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _custom ?? (_fallback ??= LoadFallback());
        }
    }

    public async Task ApplyAsync(string? url, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var image = await LoadCustomAsync(url, token).ConfigureAwait(false);
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                token.ThrowIfCancellationRequested();
                if (_disposed)
                    return;

                var previous = _custom;
                _custom = image;
                image = null;
                try
                {
                    if (previous != _custom)
                        ImageChanged?.Invoke(Image);
                }
                finally
                {
                    previous?.Dispose();
                }
            }, DispatcherPriority.Normal, token);
        }
        finally
        {
            image?.Dispose();
        }
    }

    private async Task<Bitmap?> LoadCustomAsync(string? url, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(url))
            return null;

        try
        {
            var bytes = await client.GetByteArrayAsync(url, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            using var stream = new MemoryStream(bytes, writable: false);
            return new Bitmap(stream);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unable to load the profile background image");
            return null;
        }
    }

    private static Bitmap LoadFallback()
    {
        using var stream = AssetLoader.Open(new Uri(InternalConstants.BackgroundImagePath));
        return new Bitmap(stream);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _custom?.Dispose();
        _fallback?.Dispose();
    }
}
