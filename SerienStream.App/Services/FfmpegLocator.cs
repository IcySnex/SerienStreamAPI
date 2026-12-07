using SerienStream.App.Localization;
using Microsoft.Extensions.DependencyInjection;

namespace SerienStream.App.Services;

/// <summary>
/// Resolves the ffmpeg binary for GUI apps that often lack Homebrew in PATH.
/// </summary>
public static class FfmpegLocator
{
    private static readonly string[] KnownPaths =
    [
        "/opt/homebrew/bin/ffmpeg",
        "/usr/local/bin/ffmpeg",
        "/usr/bin/ffmpeg"
    ];

    public static string? TryResolve(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var trimmed = configuredPath.Trim();

            if (Path.IsPathRooted(trimmed))
            {
                if (File.Exists(trimmed))
                    return trimmed;
            }
            else if (!IsBareCommand(trimmed))
            {
                try
                {
                    var full = Path.GetFullPath(trimmed);
                    if (File.Exists(full))
                        return full;
                }
                catch
                {
                    // ignore invalid relative paths
                }
            }
        }

        foreach (var path in KnownPaths)
        {
            if (File.Exists(path))
                return path;
        }

        return FindOnPath("ffmpeg");
    }

    public static string ResolveOrThrow(string? configuredPath)
    {
        var resolved = TryResolve(configuredPath);
        if (resolved is null)
        {
            throw new InvalidOperationException(
                App.Services.GetRequiredService<LocalizationService>().Get("Error.FfmpegNotFound"));
        }

        return resolved;
    }

    private static bool IsBareCommand(string value) =>
        !value.Contains(Path.DirectorySeparatorChar) &&
        !value.Contains(Path.AltDirectorySeparatorChar);

    private static string? FindOnPath(string fileName)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), fileName);
                if (File.Exists(candidate))
                    return candidate;
            }
            catch
            {
                // ignore bad PATH entries
            }
        }

        return null;
    }
}
