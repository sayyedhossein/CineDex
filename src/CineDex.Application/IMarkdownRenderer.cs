// بسم الله الرحمن الرحیم

using CineDex.Core;

namespace CineDex.Application;

public interface IMarkdownRenderer
{
    Task<string> RenderAsync(string templatePath, MovieData movieData, AddMovieRequest request, CancellationToken cancellationToken = default);
}
