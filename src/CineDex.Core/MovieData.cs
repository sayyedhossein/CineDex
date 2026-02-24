// بسم الله الرحمن الرحیم

namespace CineDex.Core;

public sealed class MovieData
{
    public string Title { get; init; } = string.Empty;
    public string AlsoKnownAs { get; init; } = string.Empty;
    public IReadOnlyList<string> Directors { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Writers { get; init; } = Array.Empty<string>();
    public string Year { get; init; } = string.Empty;
    public IReadOnlyList<string> Genres { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Cast { get; init; } = Array.Empty<string>();
    public string ImdbRating { get; init; } = string.Empty;
    public string Plot { get; init; } = string.Empty;
    public IReadOnlyList<string> CountriesOfOrigin { get; init; } = Array.Empty<string>();
    public string ImdbId { get; init; } = string.Empty;
    public string TmdbId { get; init; } = string.Empty;
}
