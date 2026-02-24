// بسم الله الرحمن الرحیم

using CineDex.Core;
using System.Text;
using System.Text.RegularExpressions;

namespace CineDex.Application;

public sealed class MovieCommandHandler : IMovieCommandHandler
{
    private readonly IXpathConfigLoader _xpathConfigLoader;
    private readonly IImdbScraper _imdbScraper;
    private readonly IMarkdownRenderer _markdownRenderer;
    private readonly IMarkdownWriter _markdownWriter;

    public MovieCommandHandler(
        IXpathConfigLoader xpathConfigLoader,
        IImdbScraper imdbScraper,
        IMarkdownRenderer markdownRenderer,
        IMarkdownWriter markdownWriter)
    {
        _xpathConfigLoader = xpathConfigLoader;
        _imdbScraper = imdbScraper;
        _markdownRenderer = markdownRenderer;
        _markdownWriter = markdownWriter;
    }

    public async Task<int> HandleAddAsync(AddMovieRequest request, CancellationToken cancellationToken = default)
    {
        var xpaths = await _xpathConfigLoader.LoadAsync(request.XpathsPath!, cancellationToken);
        var imdbId = request.ImdbId;

        if (string.IsNullOrWhiteSpace(imdbId))
        {
            imdbId = await _imdbScraper.ResolveImdbIdAsync(request.Title!, request.Year!.Value, cancellationToken);
            if (string.IsNullOrWhiteSpace(imdbId))
            {
                Console.Error.WriteLine("Could not resolve IMDb ID from title/year.");
                return 2;
            }
        }

        var movieData = await _imdbScraper.ScrapeByImdbIdAsync(imdbId, xpaths, cancellationToken);
        var markdown = await _markdownRenderer.RenderAsync(request.TemplatePath!, movieData, request, cancellationToken);
        var collectionDirectory = Path.Combine(request.OutputDirectory!, "Collection");
        var outputPath = await _markdownWriter.WriteAsync(collectionDirectory, movieData.Title, movieData.Year, markdown, cancellationToken);
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            Console.WriteLine("Operation canceled. File was not written.");
            return 0;
        }

        Console.WriteLine($"Movie markdown created: {outputPath}");
        return 0;
    }

    public async Task<int> HandleTop250Async(AddMovieRequest request, CancellationToken cancellationToken = default)
    {
        var outputDirectory = request.OutputDirectory!;
        Directory.CreateDirectory(outputDirectory);

        var movies = await _imdbScraper.ScrapeTop250Async(cancellationToken);
        if (movies.Count == 0)
        {
            Console.Error.WriteLine("Could not scrape IMDb Top 250 list.");
            return 2;
        }

        var content = BuildTop250Markdown(movies, outputDirectory, request.TopMoviesTemplatePath!);
        var outputPath = ResolveOutputPathWithConflictPolicy(Path.Combine(outputDirectory, "IMDB Top 250 Movies.md"));
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            Console.WriteLine("Operation canceled. File was not written.");
            return 0;
        }

        await File.WriteAllTextAsync(outputPath, content, cancellationToken);

        Console.WriteLine($"Top 250 markdown created: {outputPath}");
        return 0;
    }

    private static string ResolveOutputPathWithConflictPolicy(string path)
    {
        if (!File.Exists(path))
        {
            return path;
        }

        while (true)
        {
            Console.WriteLine($"File already exists: {path}");
            Console.Write("Choose action: [O]verwrite, [K]eep both, [C]ancel: ");
            var input = (Console.ReadLine() ?? string.Empty).Trim().ToLowerInvariant();
            if (input is "o" or "overwrite")
            {
                return path;
            }

            if (input is "k" or "keep" or "keep-both" or "keepboth")
            {
                var directory = Path.GetDirectoryName(path) ?? Directory.GetCurrentDirectory();
                var baseName = Path.GetFileNameWithoutExtension(path);
                var extension = Path.GetExtension(path);
                var counter = 2;
                while (true)
                {
                    var candidate = Path.Combine(directory, $"{baseName} ({counter}){extension}");
                    if (!File.Exists(candidate))
                    {
                        return candidate;
                    }

                    counter++;
                }
            }

            if (input is "c" or "cancel")
            {
                return string.Empty;
            }
        }
    }

    private static string BuildTop250Markdown(IReadOnlyList<Top250Movie> movies, string outputDirectory, string topMoviesTemplatePath)
    {
        var now = DateTime.Now.ToString("yyyy-MM-dd");
        var localByImdbId = ScanLocalCollection(outputDirectory);
        var lines = new StringBuilder();

        foreach (var movie in movies.OrderBy(m => m.Rank))
        {
            var title = NormalizeDisplayTitle(string.IsNullOrWhiteSpace(movie.Title) ? movie.ImdbId : movie.Title.Trim());
            var hasLocal = localByImdbId.TryGetValue(movie.ImdbId, out var localEntry);
            if (hasLocal &&
                title.StartsWith("tt", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(localEntry.Title))
            {
                title = localEntry.Title;
            }

            if (hasLocal)
            {
                lines.AppendLine($"{movie.Rank}. [{title}]({localEntry.Link})");
            }
            else
            {
                lines.AppendLine($"{movie.Rank}. {title}, [IMDB Page](https://www.imdb.com/title/{movie.ImdbId}/)");
            }
        }

        var movieList = lines.ToString().TrimEnd();
        var template = LoadTopMoviesTemplate(topMoviesTemplatePath);
        var content = template
            .Replace("{{LastImdbUpdate}}", now, StringComparison.OrdinalIgnoreCase)
            .Replace("{{MOVIE LIST}}", movieList, StringComparison.OrdinalIgnoreCase);

        return content.TrimEnd() + Environment.NewLine;
    }

    private static string LoadTopMoviesTemplate(string topMoviesTemplatePath)
    {
        if (string.IsNullOrWhiteSpace(topMoviesTemplatePath))
        {
            throw new FileNotFoundException("Top movies template path is empty.");
        }

        var path = Path.GetFullPath(topMoviesTemplatePath);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Top movies template not found: {path}");
        }

        return File.ReadAllText(path);
    }

    private static Dictionary<string, (string Link, string Title)> ScanLocalCollection(string outputDirectory)
    {
        var result = new Dictionary<string, (string Link, string Title)>(StringComparer.OrdinalIgnoreCase);
        var collectionDirectory = Path.Combine(outputDirectory, "Collection");
        if (!Directory.Exists(collectionDirectory))
        {
            return result;
        }

        var imdbRegex = new Regex(@"https?://www\.imdb\.com/title/(?<id>tt\d+)/?", RegexOptions.IgnoreCase);
        foreach (var filePath in Directory.EnumerateFiles(collectionDirectory, "*.md", SearchOption.TopDirectoryOnly))
        {
            var content = File.ReadAllText(filePath);
            var match = imdbRegex.Match(content);
            if (!match.Success)
            {
                continue;
            }

            var imdbId = match.Groups["id"].Value;
            if (string.IsNullOrWhiteSpace(imdbId))
            {
                continue;
            }

            var fileName = Path.GetFileName(filePath);
            var encodedFileName = Uri.EscapeDataString(fileName).Replace("+", "%20", StringComparison.Ordinal);
            var inferredTitle = InferTitleFromFileName(fileName);
            result[imdbId] = ($"./Collection/{encodedFileName}", inferredTitle);
        }

        return result;
    }

    private static string InferTitleFromFileName(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName).Trim();
        var match = Regex.Match(stem, @"^\d{4}\s*-\s*(?<title>.+)$");
        if (match.Success)
        {
            return match.Groups["title"].Value.Trim();
        }

        return stem;
    }

    private static string NormalizeDisplayTitle(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var normalized = value.Trim();
        const string prefix = "View title page for ";
        if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[prefix.Length..].Trim();
        }

        return Regex.Replace(normalized, @"\s+", " ");
    }
}
