// بسم الله الرحمن الرحیم

namespace CineDex.Core;

public sealed class Top250Movie
{
    public int Rank { get; init; }
    public string Title { get; init; } = string.Empty;
    public string ImdbId { get; init; } = string.Empty;
}
