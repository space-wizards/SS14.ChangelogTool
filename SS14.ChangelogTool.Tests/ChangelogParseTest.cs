using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SS14.ChangelogTool.Models;
using SS14.ChangelogTool.Models.GitHub;
using SS14.ChangelogTool.Options;
using SS14.ChangelogTool.Services;
using YamlDotNet.Serialization;

namespace SS14.ChangelogTool.Tests;

// NUnit assertion is bugged.
[SuppressMessage("Assertion", "NUnit2022:Missing property required for constraint")]
public class ChangelogParseTest
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \r\n\t")]
    public void ExtractChangelogEntries_EmptyBody_ReturnsNoEntries(string? body)
    {
        // Arrange
        var pr = new GitHubPullRequest(
            true,
            body,
            new GitHubUser("Swept"),
            null,
            new GitHubPullRequestBase("master"),
            123,
            "https://www.example.com/pull/123"
        );
        var options = CreateReleaseNotesOptions();

        // Act
        var parsed = Extract(pr, options: options);

        // Assert
        Assert.Empty(parsed);
    }

    [Fact]
    public void Test()
    {
        const string text = """
                            Did stuff!

                            :cl: Ev1__l PB323
                            - add: Did the thing
                            - remove: Removed the thing
                            - fix: A
                            - bugfix: B
                            - bug: C

                            """;

        var time = new DateTimeOffset(2021, 1, 1, 1, 1, 1, TimeSpan.Zero);
        var pr = new GitHubPullRequest(true, text, new GitHubUser("PJB"), time, new GitHubPullRequestBase("master"), 123,
            "https://www.example.com");
        IReadOnlyCollection<string> extraCategories = [];
        var parsed = Extract(pr, extraCategories);

        Assert.NotNull(parsed);
        var entry = parsed.Single().Value;
        Assert.Equal("Ev1__l PB323", entry.Author);
        Assert.Equal(time.ToString("O"), entry.Time);
        Assert.Equal("https://www.example.com", entry.Url);
        Assert.Contains(entry.Changes, x => x is { Type: "Add", Message: "Did the thing" });
        Assert.Contains(entry.Changes, x => x is { Type: "Remove", Message: "Removed the thing" });
        Assert.Contains(entry.Changes, x => x is { Type: "Fix", Message: "A" });
        Assert.Contains(entry.Changes, x => x is { Type: "Bugfix", Message: "B" });
        Assert.Contains(entry.Changes, x => x is { Type: "Bug", Message: "C" });
    }

    [Fact]
    public void TestWithoutName()
    {
        const string text = """

                            Did stuff!

                            :cl:
                            - add: Did the thing
                            - remove: Removed the thing

                            """;

        var time = new DateTimeOffset(2021, 1, 1, 1, 1, 1, TimeSpan.Zero);
        var pr = new GitHubPullRequest(true, text, new GitHubUser("Swept"), time, new GitHubPullRequestBase("master"), 123,
            "https://www.example.com");
        IReadOnlyCollection<string> extraCategories = [];
        var parsed = Extract(pr, extraCategories);

        Assert.NotNull(parsed);
        var entry = parsed.Single().Value;
        Assert.Equal("Swept", entry.Author);
        Assert.Equal(time.ToString("O"), entry.Time);
        Assert.Equal("https://www.example.com", entry.Url);
        Assert.Equal(2, entry.Changes.Count);
        Assert.Contains(entry.Changes, x => x is { Type: "Add", Message: "Did the thing" });
        Assert.Contains(entry.Changes, x => x is { Type: "Remove", Message: "Removed the thing" });
    }

    [Fact]
    public void TestMissingUserDoesNotCrash()
    {
        const string text = """
                            Did stuff!

                            :cl:
                            - add: Did the thing

                            """;

        var time = new DateTimeOffset(2021, 1, 1, 1, 1, 1, TimeSpan.Zero);
        // GitHub returns "author: null" for PRs whose author account was deleted (User deserializes to null).
        var pr = new GitHubPullRequest(true, text, null, time, new GitHubPullRequestBase("master"), 123,
            "https://www.example.com");
        IReadOnlyCollection<string> extraCategories = [];
        var parsed = Extract(pr, extraCategories);

        Assert.NotNull(parsed);
        var entry = parsed.Single().Value;
        Assert.Equal("Unknown", entry.Author);
        Assert.Contains(entry.Changes, x => x is { Type: "Add", Message: "Did the thing" });
    }

    [Fact]
    public void TestComment()
    {
        const string text = """

                            Did stuff!

                            <!-- The :cl: symbol
                            -->

                            :cl:
                            - add: Did the thing
                            - remove: Removed the thing

                            """;

        var time = new DateTimeOffset(2021, 1, 1, 1, 1, 1, TimeSpan.Zero);
        var pr = new GitHubPullRequest(true, text, new GitHubUser("Swept"), time, new GitHubPullRequestBase("master"), 123,
            "https://www.example.com");
        IReadOnlyCollection<string> extraCategories = [];
        var parsed = Extract(pr, extraCategories);

                Assert.NotNull(parsed);
        var entry = parsed.Single().Value;
        Assert.Equal("Swept", entry.Author);
        Assert.Equal(time.ToString("O"), entry.Time);
        Assert.Equal("https://www.example.com", entry.Url);
        Assert.Equal(2, entry.Changes.Count);
        Assert.Contains(entry.Changes, x => x is { Type: "Add", Message: "Did the thing" });
        Assert.Contains(entry.Changes, x => x is { Type: "Remove", Message: "Removed the thing" });
    }

    [Fact]
    public void TestBroke()
    {
        const string text =
            "Makes it possible to repair things with a welder.\r\n\r\n**Changelog**\r\n:cl: AJCM\r\n- add: Makes gravity generator and windows repairable with a lit welding tool \r\n\r\n";

        var time = new DateTimeOffset(2021, 1, 1, 1, 1, 1, TimeSpan.Zero);
        var pr = new GitHubPullRequest(true, text, new GitHubUser("AJCM-Git"), time, new GitHubPullRequestBase("master"), 123,
            "https://www.example.com");
        IReadOnlyCollection<string> extraCategories = [];
        var parsed = Extract(pr, extraCategories);

                Assert.NotNull(parsed);
        var entry = parsed.Single().Value;
        Assert.Equal("AJCM", entry.Author);
        Assert.Equal(time.ToString("O"), entry.Time);
        Assert.Equal("https://www.example.com", entry.Url);
        Assert.Single(entry.Changes);
        Assert.Contains(entry.Changes, x => x is { Type: "Add", Message: "Makes gravity generator and windows repairable with a lit welding tool" });
    }

    [Fact]
    public void TestCategory()
    {
        const string text = """

                            Did stuff!

                            :cl:
                            ADMIN:
                            - add: Did the thing
                            - remove: Removed the thing

                            """;

        var time = new DateTimeOffset(2021, 1, 1, 1, 1, 1, TimeSpan.Zero);
        var pr = new GitHubPullRequest(true, text, new GitHubUser("Swept"), time, new GitHubPullRequestBase("master"), 123,
            "https://www.example.com");
        IReadOnlyCollection<string> extraCategories = [];
        var parsed = Extract(pr, extraCategories);

                Assert.NotNull(parsed);
        var entry = parsed.Single().Value;
        Assert.Equal("Swept", entry.Author);
        Assert.Equal(time.ToString("O"), entry.Time);
        Assert.Equal("https://www.example.com", entry.Url);
        Assert.Equal(2, entry.Changes.Count);
        Assert.Contains(entry.Changes, x => x is { Type: "Add", Message: "Did the thing" });
        Assert.Contains(entry.Changes, x => x is { Type: "Remove", Message: "Removed the thing" });
    }

    [Fact]
    public void TestCategoryMulti()
    {
        const string text = """

                            Did stuff!

                            :cl:
                            ADMIN:
                            - add: Did the thing
                            - remove: Removed the thing
                            MAIN:
                            - add: Did more thing
                            - remove: Removed more thing
                            ADMIN:
                            - fix: Fix the thing
                            """;

        var time = new DateTimeOffset(2021, 1, 1, 1, 1, 1, TimeSpan.Zero);
        var pr = new GitHubPullRequest(true, text, new GitHubUser("Swept"), time, new GitHubPullRequestBase("master"), 123,
            "https://www.example.com");
        IReadOnlyCollection<string> extraCategories = ["Admin"];
        var parsed = Extract(pr, extraCategories);

                Assert.NotNull(parsed);
        Assert.Equal(2, parsed.Count);
        Assert.Contains(parsed, kvp => kvp.Key == "Admin"
            && kvp.Value.Changes.Select(change => (change.Type, change.Message)).SequenceEqual(new[]
            {
                ("Add", "Did the thing"),
                ("Remove", "Removed the thing"),
                ("Fix", "Fix the thing"),
            }));
        Assert.Contains(parsed, kvp => kvp.Key == Constants.MainCategory
            && kvp.Value.Changes.Select(change => (change.Type, change.Message)).SequenceEqual(new[]
            {
                ("Add", "Did more thing"),
                ("Remove", "Removed more thing"),
            }));
    }

    [Fact]
    public void TestCategoryInvalid()
    {
        const string text = """

                            Did stuff!

                            :cl:
                            - add: Did the thing
                            - remove: Removed the thing
                            NOTACATEGORY:
                            - add: WOW
                            """;

        var time = new DateTimeOffset(2021, 1, 1, 1, 1, 1, TimeSpan.Zero);
        var pr = new GitHubPullRequest(true, text, new GitHubUser("Swept"), time, new GitHubPullRequestBase("master"), 123,
            "https://www.example.com");
        IReadOnlyCollection<string> extraCategories = ["Admin"];
        var parsed = Extract(pr, extraCategories);

                Assert.NotNull(parsed);
        var entry = parsed.Single().Value;
        Assert.Equal("Swept", entry.Author);
        Assert.Equal(time.ToString("O"), entry.Time);
        Assert.Equal("https://www.example.com", entry.Url);
        Assert.Equal(3, entry.Changes.Count);
        Assert.Contains(entry.Changes, x => x is { Type: "Add", Message: "Did the thing" });
        Assert.Contains(entry.Changes, x => x is { Type: "Remove", Message: "Removed the thing" });
        Assert.Contains(entry.Changes, x => x is { Type: "Add", Message: "WOW" });
    }

    [Fact]
    public void ExtractChangelogEntries_SectionFormatWithMultipleTypes_ParsesAllTypes()
    {
        // Arrange
        const string text = """
                            This reverts commit 9cefa1167c9ac45f7258094129daf46b6c3516d3.

                            ## About the PR
                            Description.

                            ## Technical details
                            Details.

                            ## Release Notes
                            <!-- Bugfix: ignored comment -->
                            New feature: Added `WordWrap`.
                            Bugfix: Fixed replay writing.
                            Breaking Change: Renamed the public API.
                            Other: Changed a default.
                            Internal: Improved spawning performance.

                            ## Migrations
                            Migrate callers.
                            """;

        var pr = new GitHubPullRequest(
            true,
            text,
            new GitHubUser("Swept"),
            new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero),
            new GitHubPullRequestBase("master"),
            123,
            "https://www.example.com/pull/123"
        );
        var options = CreateReleaseNotesOptions();

        // Act
        var parsed = Extract(pr, options: options);
        var entry = parsed[Constants.MainCategory];

        // Assert
        Assert.Equal(
            [
                new ChangeDescription("New feature", "Added `WordWrap`."),
                new ChangeDescription("Bugfix", "Fixed replay writing."),
                new ChangeDescription("Breaking Change", "Renamed the public API."),
                new ChangeDescription("Other", "Changed a default."),
                new ChangeDescription("Internal", "Improved spawning performance."),
            ],
            entry.Changes
        );
    }

    [Fact]
    public void ExtractChangelogEntries_CustomizedSectionFormat_ParsesConfiguredChange()
    {
        // Arrange
        const string text = """
                            ## Changes
                            Major: Replaced the old API.
                            """;
        var options = CreateOptions();
        options.PullRequestChangelogBlockRegex =
            @"^##\s+Changes\s*\r?\n(?<changes>.*?)(?=^##\s|\z)";
        options.PullRequestChangelogEntryRegex =
            @"^(?<type>[^:\r\n]+):\s*(?<message>.+)$";
        options.AcceptedChangeTypesString = "Major";
        var pr = new GitHubPullRequest(
            true,
            text,
            new GitHubUser("Swept"),
            null,
            new GitHubPullRequestBase("master"),
            123,
            "https://www.example.com/pull/123"
        );

        // Act
        var parsed = Extract(pr, options: options);
        var change = parsed[Constants.MainCategory].Changes.Single();

        // Assert
        Assert.Equal("Major", change.Type);
        Assert.Equal("Replaced the old API.", change.Message);
    }

    [Fact]
    public void ExtractChangelogEntries_SectionFormatWithBulletLines_ParsesAllMessages()
    {
        // Arrange
        const string text = """
                            ## Release Notes
                            Bugfix:
                            - Fixed the first problem.
                            * Fixed the second problem.
                            """;
        var pr = new GitHubPullRequest(
            true,
            text,
            new GitHubUser("Swept"),
            null,
            new GitHubPullRequestBase("master"),
            123,
            "https://www.example.com/pull/123"
        );
        var options = CreateReleaseNotesOptions();

        // Act
        var parsed = Extract(pr, options: options);

        // Assert
        Assert.All(parsed[Constants.MainCategory].Changes, x => Assert.Equal("Bugfix", x.Type));
        Assert.Collection(
            parsed[Constants.MainCategory].Changes,
            change => Assert.Equal("Fixed the first problem.", change.Message),
            change => Assert.Equal("Fixed the second problem.", change.Message)
        );
    }

    [Fact]
    public void ExtractChangelogEntries_MultilineMessage_CombinesContinuationLines()
    {
        // Arrange
        const string text = """
                            ## Release Notes
                            Breaking Change: Removed the old LoadMap API.
                            All callers must use the replacement API.

                            Bugfix: Fixed entity anchoring.
                            """;
        var pr = new GitHubPullRequest(
            true,
            text,
            new GitHubUser("Swept"),
            null,
            new GitHubPullRequestBase("master"),
            123,
            "https://www.example.com/pull/123"
        );
        var options = CreateReleaseNotesOptions();

        // Act
        var parsed = Extract(pr, options: options);

        // Assert
        Assert.Collection(
            parsed[Constants.MainCategory].Changes,
            change => Assert.Equal(
                "Removed the old LoadMap API.\nAll callers must use the replacement API.",
                change.Message.ReplaceLineEndings("\n")
            ),
            change => Assert.Equal("Fixed entity anchoring.", change.Message)
        );
    }

    [Fact]
    public void ExtractChangelogEntries_DefaultChangelogBlockFormat_ParsesEntries()
    {
        // Arrange
        const string text = """
                            :cl:
                            - add: Added the feature.
                            - fix: Fixed the bug.
                            """;
        var pr = new GitHubPullRequest(
            true,
            text,
            new GitHubUser("Swept"),
            null,
            new GitHubPullRequestBase("master"),
            123,
            "https://www.example.com/pull/123"
        );

        // Act
        var parsed = Extract(pr);

        // Assert
        Assert.Collection(
            parsed[Constants.MainCategory].Changes,
            change =>
            {
                Assert.Equal("Add", change.Type);
            },
            change =>
            {
                Assert.Equal("Fix", change.Type);
            }
        );
    }

    [Fact]
    public void ChangeDescription_SerializedToYaml_OmitsReleaseNoteMetadata()
    {
        // Arrange
        var serializer = new SerializerBuilder().Build();
        var description = new ChangeDescription("Fix", "Fixed a bug.");

        // Act
        var yaml = serializer.Serialize(description);

        // Assert
        Assert.Contains("message: Fixed a bug.", yaml);
        Assert.Contains("type: Fix", yaml);
        Assert.DoesNotContain("Bugfixes", yaml);
        Assert.DoesNotContain("releaseNoteCategory", yaml, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExtractChangelogEntries_CustomRegexOverridesDefaultPatterns_ParsesCustomFormat()
    {
        // Arrange
        const string text = """
                            ::: changes by CustomAuthor
                            section> Admin
                            change> remove => Deleted an old API.
                            <!-- ignored -->
                            """;
        var options = CreateOptions();
        options.PullRequestChangelogBlockRegex =
            @"^:::\s+changes by (?<author>.+?)\s*\r?\n(?<changes>.*?)(?=\z)";
        options.PullRequestChangelogEntryRegex =
            @"(?m)^(?:section>\s+(?<category>[^\r\n]+)\r?$|change>\s+(?<type>add|remove|tweak|fix)\s+=>\s+(?<message>[^\r\n]+)\r?$)";
        options.PullRequestCommentRegex = @"<!--.*?-->";
        options.AcceptedChangeTypesString = "remove";
        var pr = new GitHubPullRequest(
            true,
            text,
            new GitHubUser("GitHubAuthor"),
            null,
            new GitHubPullRequestBase("master"),
            123,
            "https://www.example.com/pull/123"
        );

        // Act
        var parsed = Extract(pr, ["Admin"], options);
        var entry = parsed["Admin"];

        // Assert
        Assert.Equal("CustomAuthor", entry.Author);
        Assert.Equal(
            new ChangeDescription("Remove", "Deleted an old API."),
            entry.Changes.Single()
        );
    }

    [Fact]
    public void ExtractChangelogEntries_EmptyRegexOverrides_UsesDefaultPatterns()
    {
        // Arrange
        const string text = """
                            :cl:
                            - add: Added with defaults.
                            """;
        var options = CreateOptions();
        options.PullRequestChangelogBlockRegex = string.Empty;
        options.PullRequestChangelogEntryRegex = "  ";
        var pr = new GitHubPullRequest(
            true,
            text,
            new GitHubUser("Swept"),
            null,
            new GitHubPullRequestBase("master"),
            123,
            "https://www.example.com/pull/123"
        );

        // Act
        var parsed = Extract(pr, options: options);

        // Assert
        Assert.Equal(
            new ChangeDescription("Add", "Added with defaults."),
            parsed[Constants.MainCategory].Changes.Single()
        );
    }

    [Fact]
    public void ExtractChangelogEntries_AcceptedCustomChangeType_ParsesEntry()
    {
        // Arrange
        var options = CreateReleaseNotesOptions();
        options.AcceptedChangeTypesString = "New feature";
        options.PullRequestChangelogEntryRegex =
            @"^(?<type>New feature):\s*(?<message>[^\r\n]+)$";
        var pr = new GitHubPullRequest(
            true,
            "## Release Notes\nNew feature: Added a custom feature.",
            new GitHubUser("Swept"),
            null,
            new GitHubPullRequestBase("master"),
            123,
            "https://www.example.com/pull/123"
        );

        // Act
        var parsed = Extract(pr, options: options);

        // Assert
        Assert.Equal("New feature", parsed[Constants.MainCategory].Changes.Single().Type);
    }

    [Fact]
    public void ExtractChangelogEntries_UnacceptedCapturedType_IgnoresEntry()
    {
        // Arrange
        var options = CreateOptions();
        options.AcceptedChangeTypesString = "Add,Fix";
        var pr = new GitHubPullRequest(
            true,
            ":cl:\n- remove: Removed entry.",
            new GitHubUser("Swept"),
            null,
            new GitHubPullRequestBase("master"),
            123,
            "https://www.example.com/pull/123"
        );

        // Act
        var parsed = Extract(pr, options: options);

        // Assert
        Assert.Empty(parsed);
    }

    [Fact]
    public void ExtractChangelogEntries_SectionFormatConfigured_ReplacesDefaultParsing()
    {
        // Arrange
        const string text = """
                            :cl:
                            - add: Default entry.

                            ## Release Notes
                            Bugfix: Section entry.
                            """;
        var options = CreateReleaseNotesOptions();
        var pr = new GitHubPullRequest(
            true,
            text,
            new GitHubUser("Swept"),
            null,
            new GitHubPullRequestBase("master"),
            123,
            "https://www.example.com/pull/123"
        );

        // Act
        var parsed = Extract(pr, options: options);

        // Assert
        Assert.Collection(
            parsed[Constants.MainCategory].Changes,
            change => Assert.Equal("Section entry.", change.Message)
        );
    }

    [Fact]
    public void ExtractChangelogEntries_CustomRegexOverridesSectionPatterns_ParsesConfiguredFormat()
    {
        // Arrange
        const string text = """
                            == NOTES
                            feature => Added a configured feature.
                            """;
        var options = CreateOptions();
        options.PullRequestChangelogBlockRegex =
            @"^\s*==\s+NOTES\s*\r?\n(?<changes>.*?)(?=^\s*==|\z)";
        options.PullRequestChangelogEntryRegex =
            @"^(?<type>feature)\s+=>\s+(?<message>[^\r\n]+)$";
        options.AcceptedChangeTypesString = "feature";
        var pr = new GitHubPullRequest(
            true,
            text,
            new GitHubUser("Swept"),
            null,
            new GitHubPullRequestBase("master"),
            123,
            "https://www.example.com/pull/123"
        );

        // Act
        var parsed = Extract(pr, options: options);

        // Assert
        Assert.Equal(
            new ChangeDescription("Feature", "Added a configured feature."),
            parsed[Constants.MainCategory].Changes.Single()
        );
    }

    [Fact]
    public void ExtractChangelogEntries_DefaultChangelogBlockWithSectionFormatConfigured_IsIgnored()
    {
        // Arrange
        const string text = """
                            :cl: DefaultAuthor
                            - add: Added by the default block.

                            ## Release Notes
                            Bugfix: Fixed by the section block.
                            """;
        var options = CreateReleaseNotesOptions();
        var pr = new GitHubPullRequest(
            true,
            text,
            new GitHubUser("GitHubAuthor"),
            null,
            new GitHubPullRequestBase("master"),
            123,
            "https://www.example.com/pull/123"
        );

        // Act
        var parsed = Extract(pr, options: options);
        var entry = parsed[Constants.MainCategory];

        // Assert
        Assert.Collection(
            entry.Changes,
            change => Assert.Equal("Fixed by the section block.", change.Message)
        );
    }

    [Fact]
    public void OptionsValidationFailsWhenRequiredValuesMissing()
    {
        var services = new ServiceCollection();
        services.AddOptions<ChangelogToolOptions>()
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ChangelogToolOptions>, ChangelogToolOptionsValidator>();

        var provider = services.BuildServiceProvider();
        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<ChangelogToolOptions>>().Value);

        Assert.Equal(3, exception.Failures.Count());
        Assert.Contains("Configuration 'REPO' is required.", exception.Failures);
        Assert.Contains("Configuration 'CHANGELOG_REPO_PATH' is required.", exception.Failures);
        Assert.Contains("Configuration 'GITHUB_TOKEN' is required.", exception.Failures);
    }

    private static PullRequestParsingOptions CreateOptions()
    {
        return new PullRequestParsingOptions();
    }

    private static PullRequestParsingOptions CreateReleaseNotesOptions()
    {
        var options = CreateOptions();
        options.PullRequestChangelogBlockRegex =
            @"^##\s+Release Notes\s*\r?\n(?<changes>.*?)(?=^##\s|\z)";
        options.PullRequestChangelogEntryRegex =
            @"^\s*[-*]?\s*(?<type>[^:\r\n]+):[ \t]*(?:(?=[^\r\n])(?<message>.*?)(?=^\s*[-*]?\s*[^:\r\n]+\s*:|^\s*#{1,6}\s|\z)|\r?\n(?:[-*][ \t]+(?<message>[^\r\n]+)\r?\n?)+)";
        options.AcceptedChangeTypesString = "New feature,Bugfix,Breaking Change,Other,Internal";
        return options;
    }

    private static Dictionary<string, ChangelogEntry> Extract(
        GitHubPullRequest pullRequest,
        IReadOnlyCollection<string>? extraCategories = null,
        PullRequestParsingOptions? options = null)
    {
        IPullRequestParserService parser = new ChangelogParserService(
            Microsoft.Extensions.Options.Options.Create(options ?? CreateOptions())
        );

        return parser.ExtractChangelogEntries([pullRequest], extraCategories?.ToList())
            .ToDictionary(
                group => group.Key,
                group => group.Value.Single()
            );
    }
}