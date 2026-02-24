// بسم الله الرحمن الرحیم

using System.Text.RegularExpressions;
using CineDex.Application;

namespace CineDex.Infrastructure;

public sealed class MarkdownWriter : IMarkdownWriter
{
    public async Task<string> WriteAsync(string outputDirectory, string title, string year, string content, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(outputDirectory);

        var safeTitle = Regex.Replace(title, @"[^\w\s\.-]", string.Empty).Trim();
        safeTitle = Regex.Replace(safeTitle, @"\s+", " ");
        if (string.IsNullOrWhiteSpace(safeTitle))
        {
            safeTitle = "movie";
        }

        var safeYear = Regex.Match(year ?? string.Empty, @"\d{4}").Value;
        if (string.IsNullOrWhiteSpace(safeYear))
        {
            safeYear = "Unknown";
        }

        var fileName = $"{safeYear} - {safeTitle}.md";

        var path = Path.Combine(outputDirectory, fileName);
        if (File.Exists(path))
        {
            var action = PromptFileConflictAction(path);
            if (action == "cancel")
            {
                return string.Empty;
            }

            if (action == "keep-both")
            {
                path = GetNextAvailablePath(outputDirectory, safeYear, safeTitle);
            }
        }

        await File.WriteAllTextAsync(path, content, cancellationToken);
        return path;
    }

    private static string PromptFileConflictAction(string path)
    {
        while (true)
        {
            Console.WriteLine($"File already exists: {path}");
            Console.Write("Choose action: [O]verwrite, [K]eep both, [C]ancel: ");
            var input = (Console.ReadLine() ?? string.Empty).Trim().ToLowerInvariant();
            if (input is "o" or "overwrite")
            {
                return "overwrite";
            }

            if (input is "k" or "keep" or "keep-both" or "keepboth")
            {
                return "keep-both";
            }

            if (input is "c" or "cancel")
            {
                return "cancel";
            }
        }
    }

    private static string GetNextAvailablePath(string outputDirectory, string safeYear, string safeTitle)
    {
        var counter = 2;
        while (true)
        {
            var candidateName = $"{safeYear} - {safeTitle} ({counter}).md";
            var candidatePath = Path.Combine(outputDirectory, candidateName);
            if (!File.Exists(candidatePath))
            {
                return candidatePath;
            }

            counter++;
        }
    }
}
