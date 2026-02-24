// بسم الله الرحمن الرحیم

using System.Text.RegularExpressions;
using System.Text.Json;
using CineDex.Application;
using CineDex.Core;
using HtmlAgilityPack;

namespace CineDex.Infrastructure;

public sealed class ImdbScraper : IImdbScraper
{
    private static readonly Regex ImdbIdRegex = new(@"tt\d+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex HtmlTagRegex = new(@"<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex Top250StateRegexA = new(
        @"""currentRank""\s*:\s*(?<rank>\d{1,3}).{0,1200}?""titleText""\s*:\s*\{\s*""text""\s*:\s*""(?<title>(?:\\.|[^""\\])+)""\s*\}.{0,1200}?""id""\s*:\s*""(?<id>tt\d+)""",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
    private static readonly Regex Top250StateRegexB = new(
        @"""id""\s*:\s*""(?<id>tt\d+)""(?:.|[\r\n]){0,1200}?""titleText""\s*:\s*\{\s*""text""\s*:\s*""(?<title>(?:\\.|[^""\\])+)""\s*\}(?:.|[\r\n]){0,1200}?""currentRank""\s*:\s*(?<rank>\d{1,3})",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
    private static readonly string[] ChallengeIndicators =
    {
        "x-amzn-waf-action",
        "request blocked",
        "access denied",
        "bot verification",
        "automated queries",
        "g-recaptcha",
        "hcaptcha"
    };
    private static readonly string[] MoviePageIndicators =
    {
        "\"@type\":\"movie\"",
        "application/ld+json",
        "og:title",
        "/title/tt",
        "hero-rating-bar__aggregate-rating__score"
    };
    private readonly HttpClient _httpClient;

    public ImdbScraper(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<string?> ResolveImdbIdAsync(string title, int year, CancellationToken cancellationToken = default)
    {
        var encoded = Uri.EscapeDataString(title);
        var url = $"https://www.imdb.com/find/?q={encoded}&s=tt&ttype=ft&ref_=fn_ft";
        var html = await _httpClient.GetStringAsync(url, cancellationToken);

        var matches = Regex.Matches(
            html,
            @"href\s*=\s*[""'](?<href>/title/(tt\d+)/[^""']*)[""']",
            RegexOptions.IgnoreCase);
        if (matches.Count == 0)
        {
            return null;
        }

        var candidates = matches
            .Select(m => m.Groups["href"].Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var bestByYear = candidates.FirstOrDefault(href =>
        {
            var position = html.IndexOf(href, StringComparison.OrdinalIgnoreCase);
            if (position < 0)
            {
                return false;
            }

            var start = Math.Max(0, position - 220);
            var length = Math.Min(600, html.Length - start);
            var neighborhood = HtmlEntity.DeEntitize(html.Substring(start, length));
            return neighborhood.Contains(year.ToString(), StringComparison.Ordinal);
        });

        return ExtractImdbIdFromHref(bestByYear ?? candidates[0]);
    }

    public async Task<MovieData> ScrapeByImdbIdAsync(string imdbId, IDictionary<string, string> xpaths, CancellationToken cancellationToken = default)
    {
        var normalizedId = NormalizeImdbId(imdbId);
        var imdbUrl = $"https://www.imdb.com/title/{normalizedId}/";
        var html = await _httpClient.GetStringAsync(imdbUrl, cancellationToken);
        EnsurePageLooksUsable(html, imdbUrl);

        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var title = ExtractSingle(doc, xpaths, "Title");
        var year = ExtractYear(ExtractSingle(doc, xpaths, "Year"));
        var jsonLd = ExtractMovieJsonLd(html);

        if (string.IsNullOrWhiteSpace(title))
        {
            title = FirstNonEmpty(
                ExtractJsonValue(jsonLd, "name"),
                ExtractOpenGraphTitle(html),
                normalizedId);
        }

        if (string.IsNullOrWhiteSpace(year))
        {
            year = ExtractYear(FirstNonEmpty(
                ExtractJsonValue(jsonLd, "datePublished"),
                ExtractOpenGraphTitle(html)));
        }

        return new MovieData
        {
            Title = title,
            AlsoKnownAs = ExtractSingle(doc, xpaths, "AlsoKnownAs"),
            Directors = ExtractMany(doc, xpaths, "Directors"),
            Writers = ExtractMany(doc, xpaths, "Writers"),
            Year = year,
            Genres = SplitPackedList(ExtractSingle(doc, xpaths, "Genres", html, jsonLd)),
            Cast = ExtractMany(doc, xpaths, "Cast"),
            ImdbRating = ExtractSingle(doc, xpaths, "ImdbRate"),
            Plot = ExtractSingle(doc, xpaths, "Plot", html, jsonLd),
            CountriesOfOrigin = ExtractMany(doc, xpaths, "CountriesOfOrigin"),
            ImdbId = normalizedId,
            TmdbId = string.Empty
        };
    }

    public async Task<IReadOnlyList<Top250Movie>> ScrapeTop250Async(CancellationToken cancellationToken = default)
    {
        var url = "https://www.imdb.com/chart/top/";
        var html = await GetStringEnUsAsync(url, cancellationToken);
        if (string.IsNullOrWhiteSpace(html) || html.Length < 1200)
        {
            return Array.Empty<Top250Movie>();
        }

        var merged = new List<Top250Movie>();
        merged.AddRange(ExtractTop250FromPreTitleScript(html));
        merged.AddRange(ExtractTop250FromNextData(html));
        merged.AddRange(ExtractTop250FromJsonLd(html));
        merged.AddRange(ExtractTop250FromStatePayload(html));
        merged.AddRange(ExtractTop250FromAnchors(html));

        if (merged.Count == 0)
        {
            return Array.Empty<Top250Movie>();
        }

        var normalized = NormalizeTop250Movies(merged);
        return await ResolveMissingTop250TitlesAsync(normalized, cancellationToken);
    }

    private async Task<string> GetStringEnUsAsync(string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Remove("Accept-Language");
        request.Headers.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
        request.Headers.Remove("Cookie");
        request.Headers.TryAddWithoutValidation("Cookie", "lc-main=en_US");
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    private static IReadOnlyList<Top250Movie> ExtractTop250FromPreTitleScript(string html)
    {
        var match = Regex.Match(
            html,
            @"<script[^>]*>(?<payload>.*?)</script>\s*<title>\s*IMDb Top 250 movies\s*</title>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!match.Success)
        {
            return Array.Empty<Top250Movie>();
        }

        var payload = match.Groups["payload"].Value;
        if (string.IsNullOrWhiteSpace(payload))
        {
            return Array.Empty<Top250Movie>();
        }

        // Some IMDb builds wrap the payload as an escaped JS string. Unescape one level if needed.
        if (payload.Contains("\\\"currentRank\\\"", StringComparison.Ordinal) ||
            payload.Contains("\\\"id\\\"", StringComparison.Ordinal))
        {
            payload = payload
                .Replace("\\\"", "\"", StringComparison.Ordinal)
                .Replace("\\\\/", "/", StringComparison.Ordinal)
                .Replace("\\\\", "\\", StringComparison.Ordinal);
        }

        var rankRegex = new Regex(@"""currentRank""\s*:\s*(?<rank>\d{1,3})", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        var idRegex = new Regex(@"""id""\s*:\s*""(?<id>tt\d+)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        var titleRegex = new Regex(
            @"""titleText""\s*:\s*\{\s*""text""\s*:\s*""(?<title>(?:\\.|[^""\\])*)""\s*\}",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        var movies = new List<Top250Movie>();
        var rankMatches = rankRegex.Matches(payload);
        foreach (Match rankMatch in rankMatches)
        {
            if (!int.TryParse(rankMatch.Groups["rank"].Value, out var rank) || rank <= 0 || rank > 250)
            {
                continue;
            }

            var rankIndex = rankMatch.Index;
            var windowStart = Math.Max(0, rankIndex - 3000);
            var windowLength = Math.Min(6000, payload.Length - windowStart);
            var window = payload.Substring(windowStart, windowLength);
            var localRankIndex = rankIndex - windowStart;

            var id = FindNearestGroupValue(window, idRegex, localRankIndex, "id");
            var rawTitle = FindNearestGroupValue(window, titleRegex, localRankIndex, "title");
            var title = NormalizeTop250Title(JsonEncodedTextToPlain(rawTitle));

            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            movies.Add(new Top250Movie
            {
                ImdbId = id,
                Rank = rank,
                Title = string.IsNullOrWhiteSpace(title) ? id : title
            });
        }

        return movies;
    }

    private static string FindNearestGroupValue(string text, Regex regex, int anchorIndex, string groupName)
    {
        var matches = regex.Matches(text);
        var bestDistance = int.MaxValue;
        var bestValue = string.Empty;

        foreach (Match match in matches)
        {
            if (!match.Success || !match.Groups[groupName].Success)
            {
                continue;
            }

            var distance = Math.Abs(match.Index - anchorIndex);
            if (distance >= bestDistance)
            {
                continue;
            }

            bestDistance = distance;
            bestValue = match.Groups[groupName].Value;
        }

        return bestValue;
    }

    private static void EnsurePageLooksUsable(string html, string url)
    {
        var value = html ?? string.Empty;
        var low = value.ToLowerInvariant();

        if (value.Length < 1200)
        {
            throw new InvalidOperationException(
                $"IMDb returned an unusable page for {url}. " +
                "This is usually anti-bot protection or regional blocking. " +
                "Try again later or use a different network.");
        }

        var hasMovieMarkers = MoviePageIndicators.Any(marker => low.Contains(marker, StringComparison.Ordinal));
        if (hasMovieMarkers)
        {
            return;
        }

        var matchedChallengeMarkers = ChallengeIndicators
            .Where(marker => low.Contains(marker, StringComparison.Ordinal))
            .ToArray();

        if (matchedChallengeMarkers.Length > 0)
        {
            var matched = string.Join(", ", matchedChallengeMarkers);
            throw new InvalidOperationException(
                $"IMDb returned a challenge page for {url}. " +
                $"Matched markers: {matched}. " +
                "Try again later or use a different network.");
        }
    }

    private static string FirstNonEmpty(params string[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return string.Empty;
    }

    private static JsonElement? ExtractMovieJsonLd(string html)
    {
        var matches = Regex.Matches(
            html,
            "<script[^>]*type=\"application/ld\\+json\"[^>]*>(?<json>.*?)</script>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);

        foreach (Match match in matches)
        {
            var rawJson = match.Groups["json"].Value.Trim();
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                continue;
            }

            try
            {
                using var doc = JsonDocument.Parse(rawJson);
                foreach (var obj in EnumerateObjects(doc.RootElement))
                {
                    if (IsMovieType(obj))
                    {
                        return obj.Clone();
                    }
                }
            }
            catch (JsonException)
            {
                // Some pages may still encode JSON-LD entities; retry once with decoded content.
                try
                {
                    var decodedJson = HtmlEntity.DeEntitize(rawJson);
                    using var doc = JsonDocument.Parse(decodedJson);
                    foreach (var obj in EnumerateObjects(doc.RootElement))
                    {
                        if (IsMovieType(obj))
                        {
                            return obj.Clone();
                        }
                    }
                }
                catch (JsonException)
                {
                    // Ignore malformed JSON-LD blocks and continue.
                }
            }
        }

        return null;
    }

    private static IEnumerable<JsonElement> EnumerateObjects(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                yield return element;
                foreach (var property in element.EnumerateObject())
                {
                    foreach (var child in EnumerateObjects(property.Value))
                    {
                        yield return child;
                    }
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    foreach (var child in EnumerateObjects(item))
                    {
                        yield return child;
                    }
                }
                break;
        }
    }

    private static bool IsMovieType(JsonElement element)
    {
        if (!element.TryGetProperty("@type", out var typeElement))
        {
            return false;
        }

        if (typeElement.ValueKind == JsonValueKind.String)
        {
            return string.Equals(typeElement.GetString(), "Movie", StringComparison.OrdinalIgnoreCase);
        }

        if (typeElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in typeElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String &&
                    string.Equals(item.GetString(), "Movie", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsItemListType(JsonElement element)
    {
        if (!element.TryGetProperty("@type", out var typeElement))
        {
            return false;
        }

        if (typeElement.ValueKind == JsonValueKind.String)
        {
            return string.Equals(typeElement.GetString(), "ItemList", StringComparison.OrdinalIgnoreCase);
        }

        if (typeElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in typeElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String &&
                    string.Equals(item.GetString(), "ItemList", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string ExtractJsonValue(JsonElement? element, string propertyName)
    {
        if (element is null || !element.Value.TryGetProperty(propertyName, out var value))
        {
            return string.Empty;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
    }

    private static IReadOnlyList<Top250Movie> ExtractTop250FromJsonLd(string html)
    {
        var results = new List<Top250Movie>();
        var matches = Regex.Matches(
            html,
            "<script[^>]*type=\"application/ld\\+json\"[^>]*>(?<json>.*?)</script>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);

        foreach (Match match in matches)
        {
            var rawJson = match.Groups["json"].Value.Trim();
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                continue;
            }

            if (!TryExtractTop250FromJson(rawJson, results))
            {
                _ = TryExtractTop250FromJson(HtmlEntity.DeEntitize(rawJson), results);
            }
        }

        return results
            .Where(m => !string.IsNullOrWhiteSpace(m.ImdbId))
            .GroupBy(m => m.ImdbId, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(x => x.Rank).First())
            .OrderBy(m => m.Rank)
            .Take(250)
            .Select(m => new Top250Movie
            {
                Rank = m.Rank,
                ImdbId = m.ImdbId,
                Title = NormalizeTop250Title(m.Title)
            })
            .ToArray();
    }

    private static bool TryExtractTop250FromJson(string json, List<Top250Movie> results)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var obj in EnumerateObjects(doc.RootElement))
            {
                if (!IsItemListType(obj) ||
                    !obj.TryGetProperty("itemListElement", out var itemList) ||
                    itemList.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var listItem in itemList.EnumerateArray())
                {
                    var rank = 0;
                    if (listItem.TryGetProperty("position", out var position))
                    {
                        if (position.ValueKind == JsonValueKind.Number)
                        {
                            rank = position.GetInt32();
                        }
                        else if (position.ValueKind == JsonValueKind.String)
                        {
                            _ = int.TryParse(position.GetString(), out rank);
                        }
                    }

                    JsonElement movieNode = listItem;
                    if (listItem.TryGetProperty("item", out var itemNode))
                    {
                        movieNode = itemNode;
                    }

                    var movieUrl = ExtractJsonValue(movieNode, "url");
                    var imdbId = ExtractImdbIdFromHref(movieUrl);
                    if (string.IsNullOrWhiteSpace(imdbId))
                    {
                        continue;
                    }

                    var title = ExtractJsonValue(movieNode, "name");
                    if (string.IsNullOrWhiteSpace(title))
                    {
                        title = imdbId;
                    }

                    results.Add(new Top250Movie
                    {
                        Rank = rank > 0 ? rank : results.Count + 1,
                        Title = title.Trim(),
                        ImdbId = imdbId
                    });
                }
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static IReadOnlyList<Top250Movie> ExtractTop250FromAnchors(string html)
    {
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var movies = new List<Top250Movie>();
        foreach (var anchor in doc.DocumentNode.Descendants("a"))
        {
            var href = anchor.GetAttributeValue("href", string.Empty);
            if (!href.Contains("/title/tt", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var imdbId = ExtractImdbIdFromHref(href);
            if (string.IsNullOrWhiteSpace(imdbId) || movies.Any(m => m.ImdbId.Equals(imdbId, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var title = HtmlEntity.DeEntitize(HtmlTagRegex.Replace(anchor.InnerText ?? string.Empty, string.Empty)).Trim();
            if (string.IsNullOrWhiteSpace(title))
            {
                title = anchor.GetAttributeValue("aria-label", string.Empty).Trim();
            }
            if (string.IsNullOrWhiteSpace(title))
            {
                title = anchor.GetAttributeValue("title", string.Empty).Trim();
            }
            if (string.IsNullOrWhiteSpace(title))
            {
                title = imdbId;
            }

            movies.Add(new Top250Movie
            {
                Rank = movies.Count + 1,
                Title = NormalizeTop250Title(title),
                ImdbId = imdbId
            });

            if (movies.Count == 250)
            {
                break;
            }
        }

        return movies;
    }

    private static IReadOnlyList<Top250Movie> ExtractTop250FromStatePayload(string html)
    {
        var movies = new List<Top250Movie>();
        foreach (var regex in new[] { Top250StateRegexA, Top250StateRegexB })
        {
            var matches = regex.Matches(html);
            foreach (Match match in matches)
            {
                var imdbId = match.Groups["id"].Value;
                if (string.IsNullOrWhiteSpace(imdbId))
                {
                    continue;
                }

                _ = int.TryParse(match.Groups["rank"].Value, out var rank);
                var rawTitle = match.Groups["title"].Value;
                var title = JsonEncodedTextToPlain(rawTitle);

                movies.Add(new Top250Movie
                {
                    Rank = rank,
                    Title = NormalizeTop250Title(string.IsNullOrWhiteSpace(title) ? imdbId : title),
                    ImdbId = imdbId
                });
            }
        }

        return movies;
    }

    private static IReadOnlyList<Top250Movie> ExtractTop250FromNextData(string html)
    {
        var match = Regex.Match(
            html,
            "<script[^>]*id=\"__NEXT_DATA__\"[^>]*>(?<json>.*?)</script>",
            RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!match.Success)
        {
            return Array.Empty<Top250Movie>();
        }

        var rawJson = HtmlEntity.DeEntitize(match.Groups["json"].Value).Trim();
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return Array.Empty<Top250Movie>();
        }

        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var items = new List<Top250Movie>();
            foreach (var obj in EnumerateObjects(doc.RootElement))
            {
                if (!TryExtractTop250MovieFromObject(obj, out var movie))
                {
                    continue;
                }

                items.Add(movie);
            }

            return items;
        }
        catch (JsonException)
        {
            return Array.Empty<Top250Movie>();
        }
    }

    private static IReadOnlyList<Top250Movie> NormalizeTop250Movies(IEnumerable<Top250Movie> source)
    {
        var normalized = source
            .Where(m => !string.IsNullOrWhiteSpace(m.ImdbId))
            .GroupBy(m => m.ImdbId, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var ranked = group
                    .Where(x => x.Rank > 0)
                    .OrderBy(x => x.Rank)
                    .FirstOrDefault();
                var chosen = ranked ?? group.First();
                var bestTitle = group
                    .Select(x => x.Title?.Trim() ?? string.Empty)
                    .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) && !x.StartsWith("tt", StringComparison.OrdinalIgnoreCase));
                return new Top250Movie
                {
                    ImdbId = chosen.ImdbId,
                    Rank = chosen.Rank,
                    Title = NormalizeTop250Title(string.IsNullOrWhiteSpace(bestTitle) ? chosen.ImdbId : bestTitle)
                };
            })
            .OrderBy(m => m.Rank <= 0 ? int.MaxValue : m.Rank)
            .ThenBy(m => m.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        for (var i = 0; i < normalized.Count; i++)
        {
            normalized[i] = new Top250Movie
            {
                Rank = i + 1,
                Title = normalized[i].Title,
                ImdbId = normalized[i].ImdbId
            };
        }

        return normalized.Take(250).ToArray();
    }

    private static bool TryExtractTop250MovieFromObject(JsonElement obj, out Top250Movie movie)
    {
        movie = new Top250Movie();

        if (!obj.TryGetProperty("id", out var idElement) || idElement.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var imdbId = idElement.GetString() ?? string.Empty;
        if (!ImdbIdRegex.IsMatch(imdbId))
        {
            return false;
        }

        var rank = 0;
        if (obj.TryGetProperty("currentRank", out var currentRank))
        {
            rank = TryGetInt(currentRank);
        }
        if (rank <= 0 && obj.TryGetProperty("rank", out var rankElement))
        {
            rank = TryGetInt(rankElement);
        }
        if (rank <= 0 && obj.TryGetProperty("position", out var positionElement))
        {
            rank = TryGetInt(positionElement);
        }
        if (rank <= 0 || rank > 250)
        {
            return false;
        }

        var title = string.Empty;
        if (obj.TryGetProperty("titleText", out var titleText) &&
            titleText.ValueKind == JsonValueKind.Object &&
            titleText.TryGetProperty("text", out var textElement) &&
            textElement.ValueKind == JsonValueKind.String)
        {
            title = textElement.GetString() ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(title) &&
            obj.TryGetProperty("title", out var titleElement) &&
            titleElement.ValueKind == JsonValueKind.String)
        {
            title = titleElement.GetString() ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return false;
        }

        movie = new Top250Movie
        {
            Rank = rank,
            Title = title.Trim(),
            ImdbId = imdbId
        };
        return true;
    }

    private static int TryGetInt(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number))
        {
            return number;
        }

        if (element.ValueKind == JsonValueKind.String && int.TryParse(element.GetString(), out var parsed))
        {
            return parsed;
        }

        return 0;
    }

    private async Task<IReadOnlyList<Top250Movie>> ResolveMissingTop250TitlesAsync(
        IReadOnlyList<Top250Movie> movies,
        CancellationToken cancellationToken)
    {
        if (movies.Count == 0)
        {
            return movies;
        }

        var resolved = new List<Top250Movie>(movies.Count);
        foreach (var movie in movies)
        {
            if (!string.IsNullOrWhiteSpace(movie.Title) &&
                !movie.Title.StartsWith("tt", StringComparison.OrdinalIgnoreCase) &&
                !movie.Title.StartsWith("View title page for ", StringComparison.OrdinalIgnoreCase))
            {
                resolved.Add(new Top250Movie
                {
                    Rank = movie.Rank,
                    ImdbId = movie.ImdbId,
                    Title = NormalizeTop250Title(movie.Title)
                });
                continue;
            }

            var title = await FetchMovieTitleByImdbIdAsync(movie.ImdbId, cancellationToken);
            resolved.Add(new Top250Movie
            {
                Rank = movie.Rank,
                ImdbId = movie.ImdbId,
                Title = NormalizeTop250Title(string.IsNullOrWhiteSpace(title) ? movie.Title : title)
            });
        }

        return resolved;
    }

    private async Task<string> FetchMovieTitleByImdbIdAsync(string imdbId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(imdbId))
        {
            return string.Empty;
        }

        var url = $"https://www.imdb.com/title/{imdbId}/";
        var html = await GetStringEnUsAsync(url, cancellationToken);
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var jsonLd = ExtractMovieJsonLd(html);
        var title = ExtractJsonValue(jsonLd, "name");
        if (!string.IsNullOrWhiteSpace(title))
        {
            return title.Trim();
        }

        return ExtractOpenGraphTitle(html);
    }

    private static string JsonEncodedTextToPlain(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        try
        {
            using var doc = JsonDocument.Parse($"\"{input}\"");
            return doc.RootElement.GetString()?.Trim() ?? string.Empty;
        }
        catch (JsonException)
        {
            return input.Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\u0027", "'", StringComparison.Ordinal).Trim();
        }
    }

    private static string NormalizeTop250Title(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var normalized = HtmlEntity.DeEntitize(value).Trim();
        const string prefix = "View title page for ";
        if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[prefix.Length..].Trim();
        }

        normalized = Regex.Replace(normalized, @"\s+", " ").Trim();
        return normalized;
    }

    private static string ExtractOpenGraphTitle(string html)
    {
        var match = Regex.Match(
            html,
            @"<meta[^>]*property=[""']og:title[""'][^>]*content=[""'](?<content>[^""']+)[""']",
            RegexOptions.IgnoreCase);
        var content = match.Success ? HtmlEntity.DeEntitize(match.Groups["content"].Value).Trim() : string.Empty;
        if (string.IsNullOrWhiteSpace(content))
        {
            return string.Empty;
        }

        var cleaned = content.Replace(" - IMDb", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        cleaned = Regex.Replace(cleaned, @"\(\d{4}\)\s*$", string.Empty).Trim();
        return cleaned;
    }

    private static string ExtractSingle(
        HtmlDocument doc,
        IDictionary<string, string> xpaths,
        string key,
        string? html = null,
        JsonElement? jsonLd = null)
    {
        if (string.Equals(key, "Genres", StringComparison.OrdinalIgnoreCase))
        {
            var merged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var genreKey in new[] { "Genres", "GenresExtra", "GenreInterests", "GenreKeywords" })
            {
                foreach (var genre in ExtractMany(doc, xpaths, genreKey))
                {
                    if (!string.IsNullOrWhiteSpace(genre))
                    {
                        merged.Add(genre);
                    }
                }
            }

            if (merged.Count == 0 &&
                jsonLd is not null &&
                jsonLd.Value.TryGetProperty("genre", out var genreElement))
            {
                if (genreElement.ValueKind == JsonValueKind.String)
                {
                    var value = genreElement.GetString();
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        merged.Add(value.Trim());
                    }
                }
                else if (genreElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in genreElement.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.String)
                        {
                            continue;
                        }

                        var value = (item.GetString() ?? string.Empty).Trim();
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            merged.Add(value);
                        }
                    }
                }
            }

            return PackList(merged);
        }

        if (string.Equals(key, "Plot", StringComparison.OrdinalIgnoreCase))
        {
            var plot = ExtractSingleRaw(doc, xpaths, key);
            if (!string.IsNullOrWhiteSpace(plot))
            {
                return plot;
            }

            return ExtractJsonValue(jsonLd, "description");
        }

        return ExtractSingleRaw(doc, xpaths, key);
    }

    private static string ExtractSingleRaw(HtmlDocument doc, IDictionary<string, string> xpaths, string key)
    {
        if (!xpaths.TryGetValue(key, out var xpath) || string.IsNullOrWhiteSpace(xpath))
        {
            return string.Empty;
        }

        var node = doc.DocumentNode.SelectSingleNode(xpath);
        if (node is null)
        {
            return string.Empty;
        }

        return HtmlEntity.DeEntitize(node.InnerText).Trim();
    }

    private static string PackList(IEnumerable<string> values)
    {
        var clean = values
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return clean.Length == 0 ? string.Empty : string.Join("||", clean);
    }

    private static IReadOnlyList<string> SplitPackedList(string packed)
    {
        if (string.IsNullOrWhiteSpace(packed))
        {
            return Array.Empty<string>();
        }

        return packed
            .Split("||", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static IReadOnlyList<string> ExtractMany(HtmlDocument doc, IDictionary<string, string> xpaths, string key)
    {
        if (!xpaths.TryGetValue(key, out var xpath) || string.IsNullOrWhiteSpace(xpath))
        {
            return Array.Empty<string>();
        }

        var nodes = doc.DocumentNode.SelectNodes(xpath);
        if (nodes is null || nodes.Count == 0)
        {
            return Array.Empty<string>();
        }

        return nodes
            .Select(n => HtmlEntity.DeEntitize(n.InnerText).Trim())
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string NormalizeImdbId(string value)
    {
        var match = ImdbIdRegex.Match(value);
        if (!match.Success)
        {
            throw new ArgumentException($"Invalid IMDb ID: {value}");
        }

        return match.Value;
    }

    private static string ExtractImdbIdFromHref(string href)
    {
        var match = ImdbIdRegex.Match(href);
        return match.Success ? match.Value : string.Empty;
    }

    private static string ExtractYear(string raw)
    {
        var match = Regex.Match(raw, @"\d{4}");
        return match.Success ? match.Value : raw;
    }
}
