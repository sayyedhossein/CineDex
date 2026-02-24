// بسم الله الرحمن الرحیم

namespace CineDex.Core;

public sealed class AppSettings
{
    public string OutputDirectory { get; init; } = string.Empty;
    public string TemplatePath { get; init; } = string.Empty;
    public string TopMoviesTemplatePath { get; init; } = string.Empty;
    public string XpathsPath { get; init; } = string.Empty;
    public string ImdbAcceptLanguage { get; init; } = string.Empty;
    public string ImdbUserAgent { get; init; } = string.Empty;
    public string ImdbCookieHeader { get; init; } = string.Empty;
}
