// بسم الله الرحمن الرحیم

namespace CineDex.Core;

public sealed class AddMovieRequest
{
    public string? ImdbId { get; init; }
    public string? TmdbId { get; init; }
    public string? WikipediaEntry { get; init; }
    public string? LetterboxdPage { get; init; }
    public string? RottenTomatoesPage { get; init; }
    public string? Title { get; init; }
    public int? Year { get; init; }
    public string? SettingsPath { get; init; }
    public bool IsSeen { get; init; }
    public bool IsOwned { get; init; }
    public bool IsInWishList { get; init; }
    public string UserVibe { get; init; } = string.Empty;
    public string MediaLocation { get; init; } = string.Empty;
    public IReadOnlyList<DateOnly> DatesSeen { get; init; } = Array.Empty<DateOnly>();
    public string? TemplatePath { get; init; }
    public string? TopMoviesTemplatePath { get; init; }
    public string? XpathsPath { get; init; }
    public string? OutputDirectory { get; init; }
}
