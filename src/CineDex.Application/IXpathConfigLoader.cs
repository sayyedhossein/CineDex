// بسم الله الرحمن الرحیم

namespace CineDex.Application;

public interface IXpathConfigLoader
{
    Task<IDictionary<string, string>> LoadAsync(string path, CancellationToken cancellationToken = default);
}
