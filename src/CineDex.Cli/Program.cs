// بسم الله الرحمن الرحیم

using CineDex.Application;
using CineDex.Cli.Cli;
using CineDex.Core;
using CineDex.Infrastructure;

const string DefaultMovieTemplateRelativePath = "assets/templates/movie-template.md";
const string DefaultTopMoviesTemplateRelativePath = "assets/templates/top-movies-template.md";

var parser = new CliParser();
var parseResult = parser.Parse(args);

if (parseResult.ShowHelp)
{
    PrintHelp();
    return 0;
}

if (!parseResult.IsValid || parseResult.Request is null)
{
    Console.Error.WriteLine(parseResult.ErrorMessage);
    PrintHelp();
    return 1;
}

using var httpClient = new HttpClient();
var settingsLoader = new JsonAppSettingsLoader();
var settingsPath = EnsureSettingsFileExists(parseResult.Request.SettingsPath);
var settings = await settingsLoader.LoadAsync(settingsPath);
ConfigureHttpClientForImdb(httpClient, settings);
var defaultsResolver = new RequestDefaultsResolver();
var resolvedRequest = defaultsResolver.Resolve(parseResult.Request, settings);
resolvedRequest = EnsureMovieTemplateExists(resolvedRequest);
resolvedRequest = EnsureTopMoviesTemplateExists(resolvedRequest);

var handler = new MovieCommandHandler(
    new XpathConfigLoader(),
    new ImdbScraper(httpClient),
    new MarkdownRenderer(),
    new MarkdownWriter());

try
{
    return parseResult.Command switch
    {
        CliCommand.Add => await handler.HandleAddAsync(resolvedRequest),
        CliCommand.Top250 => await handler.HandleTop250Async(resolvedRequest),
        _ => 1
    };
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Error: {ex.Message}");
    return 3;
}

static void PrintHelp()
{
    Console.WriteLine(
@"CineDex CLI

Usage:
  dotnet run --project src/CineDex.Cli -- add [options]
  dotnet run --project src/CineDex.Cli -- top250 [options]

Output behavior:
  `add` writes movie files to: <output>/Collection
  `top250` writes file to:    <output>/IMDB Top 250 Movies.md

Modes:
  1) Add with IMDb ID:
     --imdb-id tt3921314

  2) Add without IMDb ID:
     --title ""Muhammad: The Messenger of God"" --year 2015

Optional switches:
  --settings ./settings.json
  --seen [true|false]           Default: false
  --owned [true|false]          Default: false
  --wishlist [true|false]       Default: false
  --vibe ""Your notes""
  --media-location ""/path/or/url""
  --dates-seen ""2025-11-11,2025-12-01""
  --rottentomatoes-page m/muhammad_the_messenger_of_god
  --tmdb-id movie/315859
  --wikipedia-entry Muhammad:_The_Messenger_of_God_(film)
  --letterboxd-page muhammad-the-messenger-of-god/
  --template assets/templates/movie-template.md
  --top-template assets/templates/top-movies-template.md
  --xpaths config/scrapers/imdb-xpaths.json
  --output ./movies

Examples:
  dotnet run --project src/CineDex.Cli -- add --imdb-id tt3921314 --seen --owned
  dotnet run --project src/CineDex.Cli -- add --title ""Muhammad: The Messenger of God"" --year 2015 --wishlist true --settings ./settings.json
  dotnet run --project src/CineDex.Cli -- top250 --settings ./settings.json");
}

static void ConfigureHttpClientForImdb(HttpClient httpClient, AppSettings settings)
{
    // Locale preference only (does not guarantee geo region).
    var acceptLanguage = string.IsNullOrWhiteSpace(settings.ImdbAcceptLanguage)
        ? "en-US,en;q=0.9"
        : settings.ImdbAcceptLanguage;
    var acceptLanguageAscii = ToAsciiOrNull(acceptLanguage);
    if (acceptLanguageAscii is not null)
    {
        httpClient.DefaultRequestHeaders.Remove("Accept-Language");
        httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", acceptLanguageAscii);
    }

    // Keep default HttpClient behavior (closest to simple working samples).
    // Only apply explicitly provided overrides from settings.json.
    if (!string.IsNullOrWhiteSpace(settings.ImdbUserAgent))
    {
        var value = ToAsciiOrNull(settings.ImdbUserAgent);
        if (value is null)
        {
            Console.Error.WriteLine("Warning: imdbUserAgent has non-ASCII characters and was ignored.");
        }
        else
        {
            httpClient.DefaultRequestHeaders.Remove("User-Agent");
            httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", value);
        }
    }

    if (!string.IsNullOrWhiteSpace(settings.ImdbCookieHeader))
    {
        var value = ToAsciiOrNull(settings.ImdbCookieHeader);
        if (value is null)
        {
            Console.Error.WriteLine("Warning: imdbCookieHeader has non-ASCII characters and was ignored.");
        }
        else
        {
            httpClient.DefaultRequestHeaders.Remove("Cookie");
            httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", value);
        }
    }
}

static string? ToAsciiOrNull(string value)
{
    if (value.Any(ch => ch > 127))
    {
        return null;
    }

    return value.Replace("\r", string.Empty, StringComparison.Ordinal)
        .Replace("\n", string.Empty, StringComparison.Ordinal)
        .Trim();
}

static string? EnsureSettingsFileExists(string? explicitSettingsPath)
{
    var targetPath = string.IsNullOrWhiteSpace(explicitSettingsPath)
        ? Path.GetFullPath("settings.json")
        : Path.GetFullPath(explicitSettingsPath);
    if (File.Exists(targetPath))
    {
        return targetPath;
    }

    var settingsDirectory = Path.GetDirectoryName(targetPath) ?? Directory.GetCurrentDirectory();
    var examplePath = Path.Combine(settingsDirectory, "settings.example.json");
    if (!File.Exists(examplePath))
    {
        throw new FileNotFoundException(
            $"Missing settings files in '{settingsDirectory}'. " +
            "Expected either settings.json or settings.example.json.");
    }

    Directory.CreateDirectory(settingsDirectory);
    File.Copy(examplePath, targetPath, overwrite: false);
    Console.WriteLine($"Created settings file: {targetPath}");
    return targetPath;
}

static AddMovieRequest EnsureMovieTemplateExists(AddMovieRequest request)
{
    var configuredTemplate = string.IsNullOrWhiteSpace(request.TemplatePath)
        ? DefaultMovieTemplateRelativePath
        : request.TemplatePath;
    var targetPath = Path.GetFullPath(configuredTemplate);
    if (File.Exists(targetPath))
    {
        return WithTemplatePath(request, targetPath);
    }

    var templateDirectory = Path.GetDirectoryName(targetPath) ?? Directory.GetCurrentDirectory();
    var sourcePath = Path.Combine(templateDirectory, "movie-template.example.md");
    if (!File.Exists(sourcePath))
    {
        throw new FileNotFoundException(
            $"Missing templates in '{templateDirectory}'. " +
            "Expected either movie-template.md or movie-template.example.md.");
    }

    Directory.CreateDirectory(templateDirectory);
    File.Copy(sourcePath, targetPath, overwrite: false);
    Console.WriteLine($"Created movie template file: {targetPath}");

    return WithTemplatePath(request, targetPath);
}

static AddMovieRequest WithTemplatePath(AddMovieRequest request, string templatePath)
{
    return new AddMovieRequest
    {
        ImdbId = request.ImdbId,
        TmdbId = request.TmdbId,
        WikipediaEntry = request.WikipediaEntry,
        LetterboxdPage = request.LetterboxdPage,
        RottenTomatoesPage = request.RottenTomatoesPage,
        Title = request.Title,
        Year = request.Year,
        SettingsPath = request.SettingsPath,
        IsSeen = request.IsSeen,
        IsOwned = request.IsOwned,
        IsInWishList = request.IsInWishList,
        UserVibe = request.UserVibe,
        MediaLocation = request.MediaLocation,
        DatesSeen = request.DatesSeen,
        TemplatePath = templatePath,
        TopMoviesTemplatePath = request.TopMoviesTemplatePath,
        XpathsPath = request.XpathsPath,
        OutputDirectory = request.OutputDirectory
    };
}

static AddMovieRequest EnsureTopMoviesTemplateExists(AddMovieRequest request)
{
    var configuredTemplate = string.IsNullOrWhiteSpace(request.TopMoviesTemplatePath)
        ? DefaultTopMoviesTemplateRelativePath
        : request.TopMoviesTemplatePath;
    var targetPath = Path.GetFullPath(configuredTemplate);
    if (File.Exists(targetPath))
    {
        return WithTopTemplatePath(request, targetPath);
    }

    var templateDirectory = Path.GetDirectoryName(targetPath) ?? Directory.GetCurrentDirectory();
    var sourcePath = Path.Combine(templateDirectory, "top-movies-template.example.md");
    if (!File.Exists(sourcePath))
    {
        throw new FileNotFoundException(
            $"Missing templates in '{templateDirectory}'. " +
            "Expected either top-movies-template.md or top-movies-template.example.md.");
    }

    Directory.CreateDirectory(templateDirectory);
    File.Copy(sourcePath, targetPath, overwrite: false);
    Console.WriteLine($"Created top movies template file: {targetPath}");
    return WithTopTemplatePath(request, targetPath);
}

static AddMovieRequest WithTopTemplatePath(AddMovieRequest request, string topTemplatePath)
{
    return new AddMovieRequest
    {
        ImdbId = request.ImdbId,
        TmdbId = request.TmdbId,
        WikipediaEntry = request.WikipediaEntry,
        LetterboxdPage = request.LetterboxdPage,
        RottenTomatoesPage = request.RottenTomatoesPage,
        Title = request.Title,
        Year = request.Year,
        SettingsPath = request.SettingsPath,
        IsSeen = request.IsSeen,
        IsOwned = request.IsOwned,
        IsInWishList = request.IsInWishList,
        UserVibe = request.UserVibe,
        MediaLocation = request.MediaLocation,
        DatesSeen = request.DatesSeen,
        TemplatePath = request.TemplatePath,
        TopMoviesTemplatePath = topTemplatePath,
        XpathsPath = request.XpathsPath,
        OutputDirectory = request.OutputDirectory
    };
}
