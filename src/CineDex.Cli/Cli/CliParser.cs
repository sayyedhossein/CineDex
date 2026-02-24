// بسم الله الرحمن الرحیم

using CineDex.Core;

namespace CineDex.Cli.Cli;

public sealed class CliParser : ICliParser
{
    public CliParseResult Parse(string[] args)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            return new CliParseResult { IsValid = true, ShowHelp = true };
        }

        var command = args[0].ToLowerInvariant();
        if (command is not ("add" or "top250"))
        {
            return Error("Supported commands are `add` and `top250`.");
        }

        var options = ParseOptions(args.Skip(1).ToArray(), out var optionError);
        if (!string.IsNullOrWhiteSpace(optionError))
        {
            return Error(optionError);
        }

        var request = BuildRequest(options);
        if (command == "add")
        {
            var validationError = Validate(request);
            if (!string.IsNullOrWhiteSpace(validationError))
            {
                return Error(validationError);
            }
        }

        return new CliParseResult
        {
            IsValid = true,
            Command = command == "add" ? CliCommand.Add : CliCommand.Top250,
            Request = request
        };
    }

    private static Dictionary<string, string?> ParseOptions(string[] args, out string error)
    {
        var options = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        error = string.Empty;

        for (var i = 0; i < args.Length; i++)
        {
            var token = args[i];
            if (!token.StartsWith("--", StringComparison.Ordinal))
            {
                error = $"Unexpected token: {token}";
                return options;
            }

            var key = token[2..];
            string? value = "true";

            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                value = args[++i];
            }

            options[key] = value;
        }

        return options;
    }

    private static AddMovieRequest BuildRequest(IReadOnlyDictionary<string, string?> options)
    {
        var seenDates = ParseDates(Get(options, "dates-seen"));

        return new AddMovieRequest
        {
            ImdbId = NormalizeImdbId(Get(options, "imdb-id")),
            TmdbId = Get(options, "tmdb-id"),
            WikipediaEntry = Get(options, "wikipedia-entry"),
            LetterboxdPage = Get(options, "letterboxd-page"),
            RottenTomatoesPage = Get(options, "rottentomatoes-page"),
            Title = Get(options, "title"),
            Year = ParseInt(Get(options, "year")),
            SettingsPath = Get(options, "settings"),
            IsSeen = ParseBool(Get(options, "seen"), defaultValue: false),
            IsOwned = ParseBool(Get(options, "owned"), defaultValue: false),
            IsInWishList = ParseBool(Get(options, "wishlist"), defaultValue: false),
            UserVibe = Get(options, "vibe") ?? string.Empty,
            MediaLocation = Get(options, "media-location") ?? string.Empty,
            DatesSeen = seenDates,
            TemplatePath = Get(options, "template"),
            TopMoviesTemplatePath = Get(options, "top-template"),
            XpathsPath = Get(options, "xpaths"),
            OutputDirectory = Get(options, "output")
        };
    }

    private static string Validate(AddMovieRequest request)
    {
        var hasImdbId = !string.IsNullOrWhiteSpace(request.ImdbId);
        var hasTitleAndYear = !string.IsNullOrWhiteSpace(request.Title) && request.Year.HasValue;

        if (!hasImdbId && !hasTitleAndYear)
        {
            return "Provide either `--imdb-id tt1234567` or both `--title` and `--year`.";
        }

        if (hasImdbId && hasTitleAndYear)
        {
            return "Use either IMDb ID or title/year, not both.";
        }

        return string.Empty;
    }

    private static IReadOnlyList<DateOnly> ParseDates(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return Array.Empty<DateOnly>();
        }

        var dates = new List<DateOnly>();
        var chunks = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var chunk in chunks)
        {
            if (DateOnly.TryParse(chunk, out var date))
            {
                dates.Add(date);
            }
        }

        return dates;
    }

    private static string? Get(IReadOnlyDictionary<string, string?> options, string key)
        => options.TryGetValue(key, out var value) ? value : null;

    private static string? NormalizeImdbId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        if (value.Contains("/title/", StringComparison.OrdinalIgnoreCase))
        {
            var match = System.Text.RegularExpressions.Regex.Match(value, @"tt\d+");
            return match.Success ? match.Value : value;
        }

        return value;
    }

    private static bool ParseBool(string? value, bool defaultValue)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return defaultValue;
        }

        return bool.TryParse(value, out var parsed) ? parsed : defaultValue;
    }

    private static int? ParseInt(string? value)
        => int.TryParse(value, out var parsed) ? parsed : null;

    private static bool IsHelp(string arg)
        => arg is "-h" or "--help" or "help";

    private static CliParseResult Error(string message)
        => new() { IsValid = false, ErrorMessage = message };
}
