// بسم الله الرحمن الرحیم

using System.Text.Json;
using CineDex.Application;
using CineDex.Core;

namespace CineDex.Infrastructure;

public sealed class JsonAppSettingsLoader : IAppSettingsLoader
{
    public async Task<AppSettings> LoadAsync(string? explicitSettingsPath, CancellationToken cancellationToken = default)
    {
        var path = ResolvePath(explicitSettingsPath);
        if (string.IsNullOrWhiteSpace(path))
        {
            return new AppSettings();
        }

        await using var stream = File.OpenRead(path);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var settings = await JsonSerializer.DeserializeAsync<AppSettings>(stream, options, cancellationToken);
        if (settings is null)
        {
            return new AppSettings();
        }

        var settingsDir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? Directory.GetCurrentDirectory();
        return new AppSettings
        {
            OutputDirectory = ResolveConfiguredPath(settings.OutputDirectory, settingsDir),
            TemplatePath = ResolveConfiguredPath(settings.TemplatePath, settingsDir),
            TopMoviesTemplatePath = ResolveConfiguredPath(settings.TopMoviesTemplatePath, settingsDir),
            XpathsPath = ResolveConfiguredPath(settings.XpathsPath, settingsDir),
            ImdbAcceptLanguage = settings.ImdbAcceptLanguage,
            ImdbUserAgent = settings.ImdbUserAgent,
            ImdbCookieHeader = settings.ImdbCookieHeader
        };
    }

    private static string ResolvePath(string? explicitSettingsPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitSettingsPath))
        {
            var explicitFullPath = Path.GetFullPath(explicitSettingsPath);
            if (!File.Exists(explicitFullPath))
            {
                throw new FileNotFoundException($"Settings file not found: {explicitSettingsPath}");
            }

            return explicitFullPath;
        }

        var currentDir = FindInDirectoryOrParents(Directory.GetCurrentDirectory(), "settings.json");
        if (!string.IsNullOrWhiteSpace(currentDir))
        {
            return currentDir;
        }

        var appDir = FindInDirectoryOrParents(AppContext.BaseDirectory, "settings.json");
        return appDir;
    }

    private static string ResolveConfiguredPath(string path, string settingsDirectory)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return path;
        }

        if (Path.IsPathRooted(path))
        {
            return path;
        }

        return Path.GetFullPath(Path.Combine(settingsDirectory, path));
    }

    private static string FindInDirectoryOrParents(string startDirectory, string fileName)
    {
        var dir = new DirectoryInfo(startDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return string.Empty;
    }
}
