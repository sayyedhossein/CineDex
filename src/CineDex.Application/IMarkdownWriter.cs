// بسم الله الرحمن الرحیم

namespace CineDex.Application;

public interface IMarkdownWriter
{
    Task<string> WriteAsync(string outputDirectory, string title, string year, string content, CancellationToken cancellationToken = default);
}
