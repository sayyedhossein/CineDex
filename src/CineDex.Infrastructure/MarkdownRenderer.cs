// بسم الله الرحمن الرحیم

using CineDex.Application;
using CineDex.Core;
using System.Text.RegularExpressions;

namespace CineDex.Infrastructure;

public sealed class MarkdownRenderer : IMarkdownRenderer
{
    public async Task<string> RenderAsync(string templatePath, MovieData movieData, AddMovieRequest request, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(templatePath))
        {
            throw new FileNotFoundException($"Template file not found: {templatePath}");
        }

        var template = await File.ReadAllTextAsync(templatePath, cancellationToken);
        var nowDate = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
        var datesSeen = request.DatesSeen.Count > 0
            ? ToYamlList(request.DatesSeen.Select(d => d.ToString("yyyy-MM-dd")))
            : (request.IsSeen ? "  - " + DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd") : string.Empty);
        var vibes = ToYamlList(ParseListInput(request.UserVibe));
        var tmdbId = request.TmdbId?.Trim() ?? movieData.TmdbId;
        var tmdbLink = string.IsNullOrWhiteSpace(tmdbId) ? string.Empty : $"https://www.themoviedb.org/{tmdbId}";
        var wikipediaEntry = request.WikipediaEntry?.Trim() ?? string.Empty;
        var wikipediaLink = string.IsNullOrWhiteSpace(wikipediaEntry) ? string.Empty : $"https://en.wikipedia.org/wiki/{wikipediaEntry}";
        var letterboxdPage = request.LetterboxdPage?.Trim() ?? string.Empty;
        var letterboxdLink = string.IsNullOrWhiteSpace(letterboxdPage) ? string.Empty : $"https://letterboxd.com/film/{letterboxdPage}";
        var rottenTomatoesPage = request.RottenTomatoesPage?.Trim() ?? string.Empty;
        var rottenTomatoesLink = string.IsNullOrWhiteSpace(rottenTomatoesPage) ? string.Empty : $"https://www.rottentomatoes.com/{rottenTomatoesPage}";
        var imdbLink = string.IsNullOrWhiteSpace(movieData.ImdbId) ? string.Empty : $"https://www.imdb.com/title/{movieData.ImdbId}/";

        var replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["{{Title}}"] = movieData.Title,
            ["{{AlsoKnownAs}}"] = movieData.AlsoKnownAs,
            ["{{Directors}}"] = ToYamlList(movieData.Directors),
            ["{{Writers}}"] = ToYamlList(movieData.Writers),
            ["{{Year}}"] = movieData.Year,
            ["{{Genres}}"] = ToYamlList(movieData.Genres),
            ["{{DateAdded}}"] = nowDate,
            ["{{ImdbId}}"] = movieData.ImdbId,
            ["{{ImdbLink}}"] = imdbLink,
            ["{{TmdbId}}"] = tmdbId ?? string.Empty,
            ["{{TmdbLink}}"] = tmdbLink,
            ["{{WikipediaEntry}}"] = wikipediaEntry,
            ["{{WikipediaLink}}"] = wikipediaLink,
            ["{{LetterboxdPage}}"] = letterboxdPage,
            ["{{LetterboxedPage}}"] = letterboxdPage,
            ["{{LetterboxdLink}}"] = letterboxdLink,
            ["{{RottenTomatoesPage}}"] = rottenTomatoesPage,
            ["{{RottenTomatoesLink}}"] = rottenTomatoesLink,
            ["{{Cast}}"] = ToYamlList(movieData.Cast),
            ["{{ImdbRating}}"] = movieData.ImdbRating,
            ["{{Plot}}"] = movieData.Plot,
            ["{{CountriesOfOrigin}}"] = ToYamlList(movieData.CountriesOfOrigin),
            ["{{IsSeen}}"] = request.IsSeen.ToString().ToLowerInvariant(),
            ["{{DatesSeen}}"] = datesSeen,
            ["{{UserVibe}}"] = vibes,
            ["{{IsOwned}}"] = request.IsOwned.ToString().ToLowerInvariant(),
            ["{{IsInWishList}}"] = request.IsInWishList.ToString().ToLowerInvariant(),
            ["{{LastImdbUpdate}}"] = nowDate,
            ["{{MediaLocation}}"] = request.MediaLocation,
            ["{{Recommendations}}"] = "- <!-- None -->"
        };

        foreach (var (placeholder, value) in replacements)
        {
            template = template.Replace(placeholder, value, StringComparison.Ordinal);
        }

        // Preserve compatibility with the malformed token in the provided template.
        template = template.Replace("{{DatesSeen}", datesSeen, StringComparison.Ordinal);
        template = Regex.Replace(template, @"dates-seen:\r?\n\s*\r?\n(?=vibe:)", "dates-seen:\n");
        template = Regex.Replace(template, @"(?m)^vibe:\r?\n\s*\r?\n(?=own:)", "vibe:\n");

        var externalLinks = new List<string>();
        if (!string.IsNullOrWhiteSpace(imdbLink))
        {
            externalLinks.Add($"[IMDb Page]({imdbLink})");
        }
        if (!string.IsNullOrWhiteSpace(rottenTomatoesLink))
        {
            externalLinks.Add($"[RottenTomatoes Page]({rottenTomatoesLink})");
        }
        if (!string.IsNullOrWhiteSpace(tmdbLink))
        {
            externalLinks.Add($"[TMDB Page]({tmdbLink})");
        }
        if (!string.IsNullOrWhiteSpace(wikipediaLink))
        {
            externalLinks.Add($"[Wikipedia Entry]({wikipediaLink})");
        }
        if (!string.IsNullOrWhiteSpace(letterboxdLink))
        {
            externalLinks.Add($"[Letterboxd Page]({letterboxdLink})");
        }

        var externalLinksLine = externalLinks.Count == 0
            ? string.Empty
            : $"- {string.Join(", ", externalLinks)}";
        template = Regex.Replace(template, @"(?m)^- \[IMDb Page\]\([^\r\n]*$", externalLinksLine);
        template = Regex.Replace(template, @"(?m)^\s*- \[TMDB Page\]\([^\r\n]*$", string.Empty);
        template = Regex.Replace(template, @"(?m)^\s*- \[Wikipedia Entry\]\([^\r\n]*$", string.Empty);
        template = Regex.Replace(template, @"(?m)^\s*- \[Letterboxd Page\]\([^\r\n]*$", string.Empty);
        template = Regex.Replace(template, @"(?m)^\s*- \[RottenTomatoes Page\]\([^\r\n]*$", string.Empty);

        if (string.IsNullOrWhiteSpace(request.MediaLocation))
        {
            template = Regex.Replace(template, @"(?m)^- \[Play\]\(\)\r?\n\r?\n?", string.Empty);
        }

        if (string.IsNullOrWhiteSpace(tmdbLink))
        {
            template = template.Replace("[TMDB Page]()", "[TMDB Page]", StringComparison.Ordinal);
        }

        template = Regex.Replace(
            template,
            @"# Recommendations\s*\r?\n(?:\s*\r?\n)*# References",
            "# Recommendations\n\n- <!-- None -->\n\n# References");

        return template;
    }

    private static string ToYamlList(IEnumerable<string> items)
    {
        var clean = items.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => $"  - {v.Trim()}").ToArray();
        return clean.Length == 0 ? string.Empty : string.Join(Environment.NewLine, clean);
    }

    private static IReadOnlyList<string> ParseListInput(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return Array.Empty<string>();
        }

        return raw
            .Split(new[] { '\n', ',' }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(v => v.StartsWith("- ", StringComparison.Ordinal) ? v[2..].Trim() : v.Trim())
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .ToArray();
    }

}
