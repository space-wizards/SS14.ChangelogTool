using Microsoft.Extensions.Options;
using SS14.ChangelogTool.Models;
using SS14.ChangelogTool.Models.GitHub;
using SS14.ChangelogTool.Options;
using System.Text.RegularExpressions;

namespace SS14.ChangelogTool.Services;

/// <inheritdoc/>
public class ChangelogParserService(
    IOptions<PullRequestParsingOptions> parsingOptions
) : IPullRequestParserService
{
    private readonly PullRequestParsingOptions _options = parsingOptions.Value;

    /// <inheritdoc/>
    public Dictionary<string, List<ChangelogEntry>> ExtractChangelogEntries(
        IEnumerable<GitHubPullRequest> pullRequests,
        List<string>? extraCategories = null
    )
    {
        var changesByCategory = new Dictionary<string, List<ChangelogEntry>>();
        foreach (var pr in pullRequests)
        {
            var parsed = ParsePrBody(pr, extraCategories ?? []);
            foreach (var (category, changelogEntry) in parsed)
            {
                if (!changesByCategory.TryGetValue(category, out var list))
                {
                    list = [];
                    changesByCategory[category] = list;
                }

                list.Add(changelogEntry);
            }
        }

        return changesByCategory;
    }

    private Dictionary<string, ChangelogEntry> ParsePrBody(
        GitHubPullRequest pr,
        IReadOnlyCollection<string> extraCategories
    )
    {
        if (string.IsNullOrWhiteSpace(pr.Body))
            return [];

        var supportedCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Constants.MainCategory };
        supportedCategories.UnionWith(extraCategories);

        // clean up comments section
        var body = _options.Comment.Replace(pr.Body, string.Empty);


        var parsedEntries = ParseBlocks(body, supportedCategories);

        return parsedEntries.GroupBy(e => e.Category)
                            .ToDictionary(
                                x => x.Key,
                                x => new ChangelogEntry
                                {
                                    Number = pr.Number,
                                    Url = pr.Url,
                                    Author = x.Select(entry => entry.Author)
                                              .FirstOrDefault(author => !string.IsNullOrWhiteSpace(author))
                                             ?? pr.Author?.Login
                                             ?? "Unknown",
                                    Changes = x.Select(entry => entry.Change)
                                               .ToList(),
                                    Time = (pr.MergedAt ?? DateTimeOffset.Now).ToString("O")
                                }
                            );
    }

    private IEnumerable<ParsedEntry> ParseBlocks(
        string body,
        HashSet<string> supportedCategories
    )
    {
        // extract blocks
        var blocks = _options.Block.Matches(body);
        // parse entries inside
        var parsedEntries = blocks.SelectMany(block => ParseBlock(supportedCategories, block));
        foreach (var entry in parsedEntries)
        {
            yield return entry;
        }
    }

    private IEnumerable<ParsedEntry> ParseBlock(
        HashSet<string> supportedCategories,
        Match block
    )
    {
        // try extract explicit author, if any
        var author = block.Groups.TryGetValue("author", out var authorGroups) && authorGroups.Success
            ? authorGroups.Value.Trim()
            : null;

        if (!block.Groups.TryGetValue("changes", out var changesGroup) || !changesGroup.Success)
            throw new InvalidOperationException("Regex returned Success but named group 'changes' was not found inside! Regex is invalid.");

        var changes = changesGroup.Value;
        var currentCategory = Constants.MainCategory;
        foreach (Match match in _options.Entry.Matches(changes))
        {
            if (match.Groups.TryGetValue("category", out var categoryTextGroup) && categoryTextGroup.Success)
            {
                // if category is supported -> use it instead of default
                var equalValue = categoryTextGroup.Value.Trim();
                if (supportedCategories.TryGetValue(equalValue, out var matchedCategory))
                    currentCategory = matchedCategory;

                continue;
            }

            var changeType = match.Groups["type"].Value.Trim();
            foreach (Capture messageCapture in match.Groups["message"].Captures)
            {
                // no message - nothing to do
                var message = messageCapture.Value.Trim();
                if (message.Length == 0)
                    continue;

                // change type is not supported
                if (!_options.AcceptedChangeTypes.Contains(changeType))
                    continue;

                yield return new ParsedEntry(
                    currentCategory,
                    author,
                    new ChangeDescription(NormalizeChangeType(changeType), message)
                );
            }
        }
    }

    private static string NormalizeChangeType(string? changeType)
    {
        if (string.IsNullOrEmpty(changeType))
            return string.Empty;

        if (char.IsUpper(changeType[0]))
            return changeType;

        return char.ToUpperInvariant(changeType[0]) + changeType[1..];
    }

    private sealed record ParsedEntry(string Category, string? Author, ChangeDescription Change);

}
