using System;
using System.Globalization;
using TiAnomalyInstaller.AppConstants.Localization;
using TiAnomalyInstaller.Logic.Services.Paths;

namespace TiAnomalyInstaller.UI.Avalonia.ViewModels.Windows;

public sealed class StartupErrorViewModel(Exception error, IInstallationPaths paths)
{
    public string Message => string.Format(CultureInfo.CurrentCulture, Strings.startup_error_details,
        paths.StorageFile, paths.StorageFile + ".bak", error.Message);
    public string Title => Strings.startup_error_title;
    public string CloseText => Strings.mw_button_exit;
    private static string Text(string key) => Strings.ResourceManager.GetString(key, CultureInfo.CurrentUICulture)!;
}
