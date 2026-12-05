using System;
using Avalonia.Threading;

namespace TiAnomalyInstaller.UI.Avalonia.Services;

public interface IUiDispatcher
{
    void Post(Action action);
}

public sealed class AvaloniaUiDispatcher : IUiDispatcher
{
    public void Post(Action action) => Dispatcher.UIThread.Post(action);
}
