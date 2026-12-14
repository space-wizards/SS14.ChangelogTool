using Microsoft.Extensions.Configuration;
using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace SS14.ChangelogTool.Options;

public class PullRequestParsingOptions
{
    /// <summary>
    /// Default regex for finding block with changelog entries, searches for :cl: inside PR body.
    /// </summary>
    private static readonly Regex DefaultBlockRegex = new(
        @"^\s*(?::cl:|🆑) *(?<author>[a-z0-9_\- ,&]+)?\s*\r?\n(?<changes>.*?)(?=^:cl:|^🆑|^\s*#{1,6}\s|^\*\*Changelog\*\*|\z)",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.Compiled
    );

    /// <summary>
    /// Default regex for finding entries inside changelog block or PR.
    /// </summary>
    private static readonly Regex DefaultEntryRegex = new(
        @"^(?:\s*(?<category>[a-z]+):\s*$| *[*-]? *(?<type>add|remove|tweak|fix|bug|bugfix): *(?<message>[^\n\r]+)\r?$)",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.Compiled
    );

    /// <summary>
    /// Default regex for fixing comments (not useful to use) blocks inside changelog block or PR.
    /// </summary>
    private static readonly Regex DefaultCommentRegex = new(
        @"(?<!\\)<!--([^>]+)(?<!\\)-->",
        RegexOptions.Compiled
    );

    public PullRequestParsingOptions()
    {
        AcceptedChangeTypesString = "Add,Remove,Fix,Tweak,Bug,Bugfix";
        Block = DefaultBlockRegex;
        Entry = DefaultEntryRegex;
        Comment = DefaultCommentRegex;
    }

    /// <summary>
    /// Comma-separated change types accepted and written by the tool.
    /// </summary>
    [ConfigurationKeyName("ACCEPTED_CHANGE_TYPES")]
    public string AcceptedChangeTypesString
    {
        get;
        set
        {
            field = value;
            AcceptedChangeTypes = value
                                  .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                                  .Distinct(StringComparer.OrdinalIgnoreCase)
                                  .ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Pre-baked set of accepted change types for code to use.
    /// </summary>
    public FrozenSet<string> AcceptedChangeTypes { get; private set; }


    /// <summary>
    /// Regex locating the changelog block. Named group <c>changes</c> is required;
    /// optional author data must use named group <c>author</c>.
    /// </summary>
    [ConfigurationKeyName("PULL_REQUEST_CHANGELOG_BLOCK_REGEX")]
    public string? PullRequestChangelogBlockRegex
    {
        get;
        set
        {
            field = value;
            Block = GetConfiguredRegex(value, DefaultBlockRegex);
        } }

    /// <summary>
    /// Regex locating entries in the changelog block. Named groups <c>type</c> and <c>message</c> are required.
    /// </summary>
    [ConfigurationKeyName("PULL_REQUEST_CHANGELOG_ENTRY_REGEX")]
    public string? PullRequestChangelogEntryRegex 
    {
        get;
        set
        {
            field = value;
            Entry = GetConfiguredRegex(value, DefaultEntryRegex);
        }
    }

    /// <summary>
    /// Regex override for comments removed before parsing.
    /// </summary>
    [ConfigurationKeyName("PULL_REQUEST_COMMENT_REGEX")]
    public string? PullRequestCommentRegex
    { 
        get;
        set
        {
            field = value;
            Comment = GetConfiguredRegex(value, DefaultCommentRegex);
        }
    }

    /// <summary>
    /// Default regex for finding block with changelog entries, searches for :cl: inside PR body.
    /// </summary>
    public Regex Block { get; private set; }

    /// <summary>
    /// Default regex for finding entries inside changelog block or PR.
    /// </summary>
    public Regex Entry { get; private set; }

    /// <summary>
    /// Default regex for fixing comments (not useful to use) blocks inside changelog block or PR.
    /// </summary>
    public Regex Comment { get; private set; }

    private static Regex GetConfiguredRegex(string? configured, Regex defaultRegex)
    {
        return string.IsNullOrWhiteSpace(configured)
            ? defaultRegex
            : new Regex(configured, defaultRegex.Options);
    }
}