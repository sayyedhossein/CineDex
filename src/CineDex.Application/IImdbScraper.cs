// بسم الله الرحمن الرحیم

using CineDex.Core;

namespace CineDex.Application;

public interface IImdbScraper
{
    Task<string?> ResolveImdbIdAsync(string title, int year, CancellationToken cancellationToken = default);
    Task<MovieData> ScrapeByImdbIdAsync(string imdbId, IDictionary<string, string> xpaths, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Top250Movie>> ScrapeTop250Async(CancellationToken cancellationToken = default);
}
