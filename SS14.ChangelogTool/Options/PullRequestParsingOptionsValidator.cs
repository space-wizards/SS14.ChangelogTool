using Microsoft.Extensions.Options;
using System.Text.RegularExpressions;

namespace SS14.ChangelogTool.Options;

internal class PullRequestParsingOptionsValidator : IValidateOptions<PullRequestParsingOptions>
{
    public ValidateOptionsResult Validate(string? name, PullRequestParsingOptions options)
    {
        var failures = new List<string>();

        var acceptedTypes = options.AcceptedChangeTypes;
        if (acceptedTypes.Count == 0)
            failures.Add("Configuration 'ACCEPTED_CHANGE_TYPES' cannot be empty.");

        ValidateRegex(
            options.PullRequestChangelogBlockRegex,
            "PULL_REQUEST_CHANGELOG_BLOCK_REGEX",
            failures,
            namedGroups: ["changes"]
        );
        ValidateRegex(
            options.PullRequestChangelogEntryRegex,
            "PULL_REQUEST_CHANGELOG_ENTRY_REGEX",
            failures,
            namedGroups: ["type", "message"]
        );
        ValidateRegex(options.PullRequestCommentRegex, "PULL_REQUEST_COMMENT_REGEX", failures);

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }


    private static void ValidateRegex(
        string? pattern,
        string configurationKey,
        List<string> failures,
        IReadOnlyCollection<string>? namedGroups = null)
    {
        if (string.IsNullOrWhiteSpace(pattern))
            return;

        try
        {
            var regex = new Regex(pattern);
            foreach (var requiredGroup in namedGroups ?? [])
            {
                if (!regex.GetGroupNames().Contains(requiredGroup))
                    failures.Add(
                        $"Configuration '{configurationKey}' must contain the named capture group '{requiredGroup}'."
                    );
            }
        }
        catch (ArgumentException exception)
        {
            failures.Add($"Configuration '{configurationKey}' is not a valid regex: {exception.Message}");
        }
    }
}