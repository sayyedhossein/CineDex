// بسم الله الرحمن الرحیم

using CineDex.Core;

namespace CineDex.Application;

public sealed class RequestDefaultsResolver
{
    public AddMovieRequest Resolve(AddMovieRequest request, AppSettings settings)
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
            OutputDirectory = FirstNonEmpty(request.OutputDirectory, settings.OutputDirectory, "movies"),
            TemplatePath = FirstNonEmpty(request.TemplatePath, settings.TemplatePath, "assets/templates/movie-template.md"),
            TopMoviesTemplatePath = FirstNonEmpty(request.TopMoviesTemplatePath, settings.TopMoviesTemplatePath, "assets/templates/top-movies-template.md"),
            XpathsPath = FirstNonEmpty(request.XpathsPath, settings.XpathsPath, "config/scrapers/imdb-xpaths.json")
        };
    }

    private static string FirstNonEmpty(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return string.Empty;
    }
}
