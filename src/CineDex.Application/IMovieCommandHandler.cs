// بسم الله الرحمن الرحیم

using CineDex.Core;

namespace CineDex.Application;

public interface IMovieCommandHandler
{
    Task<int> HandleAddAsync(AddMovieRequest request, CancellationToken cancellationToken = default);
    Task<int> HandleTop250Async(AddMovieRequest request, CancellationToken cancellationToken = default);
}
