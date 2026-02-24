// بسم الله الرحمن الرحیم

namespace CineDex.Core;

public sealed class CliParseResult
{
    public bool IsValid { get; init; }
    public bool ShowHelp { get; init; }
    public string ErrorMessage { get; init; } = string.Empty;
    public CliCommand Command { get; init; } = CliCommand.Add;
    public AddMovieRequest? Request { get; init; }
}
