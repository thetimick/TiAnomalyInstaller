using System.Runtime.InteropServices;
using System.Text;

namespace TiAnomalyInstaller.Logic.Services.Paths;

public interface IInstallationPathPolicy
{
    string ResolveArchiveFile(string fileName);
    string ResolveDestination(string relativePath);
    void EnsureContained(string root, string path);
}

public sealed class InstallationPathPolicy(IInstallationPaths paths) : IInstallationPathPolicy
{
    private static readonly char[] Separators = ['/', '\\'];
    private static readonly char[] InvalidNameCharacters = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    public string ResolveArchiveFile(string fileName)
    {
        ValidateSegment(fileName, nameof(fileName));
        var path = Path.GetFullPath(fileName, paths.Downloads);
        EnsureContained(paths.Downloads, path);
        return path;
    }

    public string ResolveDestination(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        if (relativePath.Length == 0 || relativePath[0] is '/' or '\\')
            throw new ArgumentException("The destination must be a relative directory path.", nameof(relativePath));

        var segments = relativePath.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        foreach (var segment in segments)
            ValidateSegment(segment, nameof(relativePath));

        if (segments[0].Equals("Storage", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Installer storage cannot be an archive destination.", nameof(relativePath));

        var path = Path.GetFullPath(Path.Combine(segments), paths.Root);
        EnsureContained(paths.Root, path);
        return path;
    }

    public void EnsureContained(string root, string path)
    {
        if (!Path.IsPathFullyQualified(root))
            throw new ArgumentException("The root must be an absolute path.", nameof(root));
        if (!Path.IsPathFullyQualified(path))
            throw new ArgumentException("The path must be absolute.", nameof(path));

        var volume = Path.GetPathRoot(path)!;
        var segments = path[volume.Length..].Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries
        );
        foreach (var segment in segments)
            ValidateSegment(segment, nameof(path));

        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var rootPrefix = Path.EndsInDirectorySeparator(fullRoot) ? fullRoot : fullRoot + Path.DirectorySeparatorChar;
        if (!fullPath.Equals(fullRoot, PathComparison) && !fullPath.StartsWith(rootPrefix, PathComparison))
            throw new ArgumentException("The path is outside the permitted root.", nameof(path));

        // Check the ancestors of the allowed root as well as the path below it.
        var current = volume;
        foreach (var segment in segments)
        {
            current = Path.Combine(current, segment);
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new ArgumentException("The path traverses a reparse point.", nameof(path));
                if (OperatingSystem.IsWindows() && segment.Contains('~'))
                    RejectShortAlias(current, nameof(path));
            }
            catch (FileNotFoundException)
            {
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
        }
    }

    private static void RejectShortAlias(string path, string parameter)
    {
        var buffer = new StringBuilder(32768);
        var length = GetLongPathName(path, buffer, (uint)buffer.Capacity);
        if (length == 0 || length >= buffer.Capacity)
            throw new ArgumentException("The canonical Windows path could not be verified.", parameter);
        if (!path.Equals(buffer.ToString(), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Windows short path aliases are not allowed.", parameter);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathName(string shortPath, StringBuilder longPath, uint length);

    private static void ValidateSegment(string segment, string parameter)
    {
        ArgumentNullException.ThrowIfNull(segment, parameter);
        if (segment.Length == 0 || segment[^1] is '.' or ' ' ||
            segment.IndexOfAny(InvalidNameCharacters) >= 0 ||
            segment.Any(character => character < ' ') || IsWindowsDeviceName(segment))
        {
            throw new ArgumentException("The path contains an invalid file or directory name.", parameter);
        }
    }

    private static bool IsWindowsDeviceName(string segment)
    {
        var extension = segment.IndexOf('.');
        var name = (extension >= 0 ? segment[..extension] : segment).TrimEnd(' ').ToUpperInvariant();
        return name is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
               name.Length == 4 && (name.StartsWith("COM", StringComparison.Ordinal) ||
                                    name.StartsWith("LPT", StringComparison.Ordinal)) &&
               name[3] is >= '1' and <= '9' or '¹' or '²' or '³';
    }
}

public static class InstallationPathPolicyExtensions
{
    public static void EnsureTreeContained(
        this IInstallationPathPolicy policy,
        string root,
        string directory,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        policy.EnsureContained(root, directory);
        if (!Directory.Exists(directory))
            return;

        foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
        {
            token.ThrowIfCancellationRequested();
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("The directory contains a reparse point.", nameof(directory));
            if ((entry.Attributes & FileAttributes.Directory) != 0)
                policy.EnsureTreeContained(root, entry.FullName, token);
        }
    }
}
