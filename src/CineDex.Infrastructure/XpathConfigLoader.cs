// بسم الله الرحمن الرحیم

using System.Text.Json;
using CineDex.Application;

namespace CineDex.Infrastructure;

public sealed class XpathConfigLoader : IXpathConfigLoader
{
    public async Task<IDictionary<string, string>> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"XPath config file not found: {path}");
        }

        await using var stream = File.OpenRead(path);
        var map = await JsonSerializer.DeserializeAsync<Dictionary<string, string>>(stream, cancellationToken: cancellationToken);

        return map ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }
}
