using Microsoft.Extensions.Logging;
using SS14.ChangelogTool.Models;
using System.Text;
using System.Text.RegularExpressions;

namespace SS14.ChangelogTool.Services;

public sealed class ReleaseNotesUpdater(
    ILogger<ReleaseNotesUpdater> logger
)
{
    public void Publish(
        string releaseNotesPath,
        Dictionary<string, List<ChangelogEntry>> changelogParts,
        IReadOnlyCollection<int> revertedPullRequestNumbers,
        string version,
        bool overwriteVersion
    )
    {
        var content = File.ReadAllText(releaseNotesPath);
        var sameVersionInFile = Regex.Match(
            content,
            $@"(?m)^\s{{0,3}}##[ \t]+{Regex.Escape(version)}[ \t]*\r?$",
            RegexOptions.IgnoreCase
        );
        if (sameVersionInFile.Success && !overwriteVersion)
            throw new InvalidOperationException(
                $"Found version '{version}' already in release notes and 'overwrite' options is set to false."
            );

        var templateEnd = Regex.Match(content, @"(?m)^END TEMPLATE-->\s*$", RegexOptions.IgnoreCase);
        if (!templateEnd.Success)
            throw new InvalidDataException(
                $"Release notes file '{releaseNotesPath}' has no 'END TEMPLATE-->' marker. "
                + $"It is mandatory for new file format."
            );

        var nonRevertedEntries = changelogParts.Values
                                             .SelectMany(entries => entries)
                                             .Where(entry => !revertedPullRequestNumbers.Contains(entry.Number));

        var changesByType = nonRevertedEntries.OrderBy(entry => entry.Time)
                                              .SelectMany(entry => entry.Changes)
                                              .GroupBy(change => change.Type)
                                              .ToDictionary(
                                                  group => group.Key,
                                                  group => group.Select(change => change.Message)
                                                                .Distinct()
                                                                .ToList()
                                              );

        var newReleaseText = RenderRelease(version, changesByType);

        // if we are not replacing - start and end of replace are same index
        var replaceStart = templateEnd.Index + templateEnd.Length;
        var replaceEnd = replaceStart;

        if (sameVersionInFile.Success)
        {
            logger.LogInformation("Release {Version} already exists; replacing it.", version);

            // simplified regex for anything that should look like a new version line
            var nextReleaseInFile = Regex.Match(
                content[(sameVersionInFile.Index + sameVersionInFile.Length)..],
                @"(?m)^\s{0,3}##[ \t]+.+\r?$",
                RegexOptions.IgnoreCase
            );
            // replacing same version, end of block to replace is previous version
            replaceStart = sameVersionInFile.Index;
            replaceEnd = nextReleaseInFile.Success
                ? sameVersionInFile.Index + sameVersionInFile.Length + nextReleaseInFile.Index
                : content.Length;
        }

        var updated = content[..replaceStart].TrimEnd('\r', '\n')
                      + Environment.NewLine
                      + Environment.NewLine
                      + newReleaseText.TrimEnd('\r', '\n')
                      + Environment.NewLine
                      + Environment.NewLine
                      + content[replaceEnd..].TrimStart('\r', '\n');

        File.WriteAllText(releaseNotesPath, updated);
    }

    private static string RenderRelease(
        string version,
        IReadOnlyDictionary<string, List<string>> changesByType
    )
    {
        var builder = new StringBuilder();
        builder.Append("## ").Append(version).AppendLine();
        foreach (var (changeType, messages) in changesByType)
        {
            builder.AppendLine().Append("### ").Append(changeType).AppendLine().AppendLine();
            if (messages.Count == 0)
                continue;

            foreach (var message in messages)
            {
                builder.Append("* ")
                       .Append(message)
                       .AppendLine();
            }
        }

        builder.AppendLine();
        return builder.ToString();
    }
}
