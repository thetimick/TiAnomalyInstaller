// ⠀
// OrganizerService.cs
// TiAnomalyInstaller.Logic.Services
// 
// Created by the_timick on 09.01.2026.
// ⠀

using TiAnomalyInstaller.Logic.Services.Paths;

namespace TiAnomalyInstaller.Logic.Services;

public interface IOrganizerService
{
    public Task ConfigureAsync(string profile, CancellationToken token);

}

public sealed partial class OrganizerService(
    IInstallationPaths paths,
    IInstallationPathPolicy pathPolicy,
    TiAnomalyInstaller.Logic.Services.IO.IAtomicFileWriter writer
): IOrganizerService
{
    public async Task ConfigureAsync(string profile, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var fileName = paths.OrganizerConfig;
        pathPolicy.EnsureContained(paths.Organizer, fileName);
        var template = ConfigTemplate
            .Replace("<profile>", profile)
            .Replace("<template-vanilla>", paths.Vanilla.Replace(@"\", @"\\"))
            .Replace("<binary-template-vanilla>", paths.Vanilla.Replace(@"\", "/"))
            .Replace("<binary-template-organizer>", paths.Organizer.Replace(@"\", "/"));
        var content = File.Exists(fileName)
            ? MergeExisting(await File.ReadAllTextAsync(fileName, token), template)
            : template;
        pathPolicy.EnsureContained(paths.Organizer, fileName);
        await writer.WriteAsync(fileName, content, token);
    }
}

public partial class OrganizerService
{
    private static string MergeExisting(string existing, string template)
    {
        var newline = existing.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = existing.Replace("\r\n", "\n").Split('\n').ToList();
        var defaults = ReadValues(template);
        var values = ReadValues(existing);
        foreach (var value in defaults.Where(pair => pair.Key.Section == "[General]"))
        {
            if (value.Key.Key == "gamePath" || !values.ContainsKey(value.Key))
                SetValue(lines, value.Key.Section, value.Key.Key, value.Value);
        }
        var templateTitles = defaults.Where(pair => pair.Key.Section == "[customExecutables]" && pair.Key.Key.EndsWith("\\title", StringComparison.Ordinal))
            .ToDictionary(pair => pair.Value, pair => pair.Key.Key[..pair.Key.Key.IndexOf('\\')]);
        foreach (var title in values.Where(pair => pair.Key.Section == "[customExecutables]" && pair.Key.Key.EndsWith("\\title", StringComparison.Ordinal)))
        {
            if (!templateTitles.TryGetValue(title.Value, out var templateIndex)) continue;
            var actualIndex = title.Key.Key[..title.Key.Key.IndexOf('\\')];
            foreach (var suffix in new[] { "\\binary", "\\workingDirectory" })
                SetValue(lines, "[customExecutables]", actualIndex + suffix, defaults[("[customExecutables]", templateIndex + suffix)]);
        }
        if (!lines.Any(line => line.Trim() == "[customExecutables]"))
            foreach (var value in defaults.Where(pair => pair.Key.Section == "[customExecutables]"))
                SetValue(lines, value.Key.Section, value.Key.Key, value.Value);
        return string.Join(newline, lines);
    }

    private static Dictionary<(string Section, string Key), string> ReadValues(string content)
    {
        var result = new Dictionary<(string Section, string Key), string>();
        var section = "";
        foreach (var line in content.Replace("\r\n", "\n").Split('\n'))
        {
            if (line.TrimStart().StartsWith(';') || line.TrimStart().StartsWith('#')) continue;
            if (line.Trim().StartsWith('[')) { section = line.Trim(); continue; }
            var split = line.IndexOf('=');
            if (split > 0) result[(section, line[..split].Trim())] = line[(split + 1)..];
        }
        return result;
    }

    private static void SetValue(List<string> lines, string section, string key, string value)
    {
        var header = lines.FindIndex(line => line.Trim() == section);
        if (header < 0) { lines.Add(section); lines.Add(key + "=" + value); return; }
        var end = header + 1;
        while (end < lines.Count && !lines[end].TrimStart().StartsWith('['))
        {
            var split = lines[end].IndexOf('=');
            if (split > 0 && lines[end][..split].Trim() == key) { lines[end] = key + "=" + value; return; }
            end++;
        }
        lines.Insert(end, key + "=" + value);
    }
        private const string ConfigTemplate = 
            """
            [General]
            gameName=STALKER Anomaly
            gamePath=@ByteArray(<template-vanilla>)
            selected_profile=@ByteArray(<profile>)
            version=2.5.2
            first_start=false

            [customExecutables]
            size=10
            1\arguments=
            1\binary=<binary-template-vanilla>/AnomalyLauncher.exe
            1\hide=false
            1\ownicon=true
            1\steamAppID=
            1\title=Anomaly Launcher
            1\toolbar=false
            1\workingDirectory=<binary-template-vanilla>
            2\arguments=
            2\binary=<binary-template-vanilla>/bin/AnomalyDX11AVX.exe
            2\hide=false
            2\ownicon=true
            2\steamAppID=
            2\title=Anomaly (DX11-AVX)
            2\toolbar=false
            2\workingDirectory=<binary-template-vanilla>/bin
            3\arguments=
            3\binary=<binary-template-vanilla>/bin/AnomalyDX11.exe
            3\hide=false
            3\ownicon=true
            3\steamAppID=
            3\title=Anomaly (DX11)
            3\toolbar=false
            3\workingDirectory=<binary-template-vanilla>/bin
            4\arguments=
            4\binary=<binary-template-vanilla>/bin/AnomalyDX10AVX.exe
            4\hide=false
            4\ownicon=true
            4\steamAppID=
            4\title=Anomaly (DX10-AVX)
            4\toolbar=false
            4\workingDirectory=<binary-template-vanilla>/bin
            5\arguments=
            5\binary=<binary-template-vanilla>/bin/AnomalyDX10.exe
            5\hide=false
            5\ownicon=true
            5\steamAppID=
            5\title=Anomaly (DX10)
            5\toolbar=false
            5\workingDirectory=<binary-template-vanilla>/bin
            6\arguments=
            6\binary=<binary-template-vanilla>/bin/AnomalyDX9AVX.exe
            6\hide=false
            6\ownicon=true
            6\steamAppID=
            6\title=Anomaly (DX9-AVX)
            6\toolbar=false
            6\workingDirectory=<binary-template-vanilla>/bin
            7\arguments=
            7\binary=<binary-template-vanilla>/bin/AnomalyDX9.exe
            7\hide=false
            7\ownicon=true
            7\steamAppID=
            7\title=Anomaly (DX9)
            7\toolbar=false
            7\workingDirectory=<binary-template-vanilla>/bin
            8\arguments=
            8\binary=<binary-template-vanilla>/bin/AnomalyDX8AVX.exe
            8\hide=false
            8\ownicon=true
            8\steamAppID=
            8\title=Anomaly (DX8-AVX)
            8\toolbar=false
            8\workingDirectory=<binary-template-vanilla>/bin
            9\arguments=
            9\binary=<binary-template-vanilla>/bin/AnomalyDX8.exe
            9\hide=false
            9\ownicon=true
            9\steamAppID=
            9\title=Anomaly (DX8)
            9\toolbar=false
            9\workingDirectory=<binary-template-vanilla>/bin
            10\arguments=\"<template-vanilla>\"
            10\binary=<binary-template-organizer>/explorer++/Explorer++.exe
            10\hide=false
            10\ownicon=true
            10\steamAppID=
            10\title=Explore Virtual Folder
            10\toolbar=false
            10\workingDirectory=<binary-template-organizer>/explorer++
            """;
}
