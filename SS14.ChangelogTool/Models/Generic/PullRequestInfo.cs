namespace SS14.ChangelogTool.Models.Generic;

// This can be used with GitHub directly, and Forgejo just redirects some fields to fit this standard.
public record PullRequestInfo(
    bool Merged,
    string? Body,
    UserInfo? Author,
    DateTimeOffset? MergedAt,
    GitRefInfo? Base,
    int Number,
    string Url
);
