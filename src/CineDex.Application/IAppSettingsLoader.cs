// بسم الله الرحمن الرحیم

using CineDex.Core;

namespace CineDex.Application;

public interface IAppSettingsLoader
{
    Task<AppSettings> LoadAsync(string? explicitSettingsPath, CancellationToken cancellationToken = default);
}
