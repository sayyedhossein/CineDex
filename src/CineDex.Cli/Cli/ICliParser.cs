// بسم الله الرحمن الرحیم

using CineDex.Core;

namespace CineDex.Cli.Cli;

public interface ICliParser
{
    CliParseResult Parse(string[] args);
}
