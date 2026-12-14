using Microsoft.Extensions.Logging.Abstractions;
using SS14.ChangelogTool.Models;
using SS14.ChangelogTool.Services;
using System.Text.RegularExpressions;

namespace SS14.ChangelogTool.Tests;

public sealed class ReleaseNotesFileManagerTest : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    [Fact]
    public void Publish_NewVersion_WritesNotesAndPreservesExistingVersions()
    {
        // Arrange
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "RELEASE-NOTES.md");
        File.WriteAllText(path, """
                               # Release notes

                               <!--START TEMPLATE
                               ## vvv.v.v-suffix

                               ### Breaking changes

                               *None yet*

                               ### New features

                               * Existing feature.

                               ### Bugfixes

                               *None yet*

                               ### Other

                               *None yet*

                               ### Internal

                               *None yet*

                               END TEMPLATE-->

                               ## 1.0.0

                               ### Bugfixes

                               * Old fix.
                               """);
        var updater = CreateUpdater();
        var entries = Entries(
            ("New features", "Added the thing.", 10),
            ("Bugfixes", "Fixed the bug.", 11),
            ("Bugfixes", "Fixed the bug.", 11)
        );

        // Act
        updater.Publish(path, entries, [], "2.0.0", false);
        var updated = File.ReadAllText(path);

        // Assert
        Assert.Equal("""
                     # Release notes
                     
                     <!--START TEMPLATE
                     ## vvv.v.v-suffix
                     
                     ### Breaking changes
                     
                     *None yet*
                     
                     ### New features
                     
                     * Existing feature.
                     
                     ### Bugfixes
                     
                     *None yet*
                     
                     ### Other
                     
                     *None yet*
                     
                     ### Internal
                     
                     *None yet*
                     
                     END TEMPLATE-->
                     
                     ## 2.0.0
                     
                     ### New features
                     
                     * Added the thing.
                     
                     ### Bugfixes
                     
                     * Fixed the bug.
                     
                     ## 1.0.0
                     
                     ### Bugfixes
                     
                     * Old fix.
                     """, updated);
        Assert.Contains("* Added the thing.", updated);
    }

    [Fact]
    public void Publish_ChangeType_IsRenderedAsSectionHeading()
    {
        // Arrange
        var path = CreateBareTemplateReleaseNotesFile();
        var updater = CreateUpdater();
        var entries = Entries(("Bugfixes", "Fixed a section heading.", 10));

        // Act
        updater.Publish(path, entries, [], "2.0.0", false);
        var updated = File.ReadAllText(path);

        // Assert
        Assert.Contains("### Bugfixes", updated);
    }

    [Fact]
    public void Publish_ExistingVersionWithOverwrite_ReplacesVersionBlock()
    {
        // Arrange
        var path = CreateBareTemplateReleaseNotesFile();
        var updater = CreateUpdater();
        var original = Entries(("Bugfixes", "Fixed the original bug.", 10));
        updater.Publish(path, original, [], "2.0.0", false);
        var first = File.ReadAllText(path);
        var replacement = Entries(("Bugfixes", "Fixed the replacement bug.", 11));

        // Act
        updater.Publish(path, replacement, [], "2.0.0", true);
        var updated = File.ReadAllText(path);

        // Assert
        Assert.NotEqual(first, updated);
        Assert.DoesNotContain("Fixed the original bug.", updated);
        Assert.Contains("Fixed the replacement bug.", updated);
        Assert.Single(Regex.Matches(updated, @"(?m)^## 2\.0\.0\r?$"));
    }

    [Fact]
    public void Publish_ExistingVersionWithoutOverwrite_ThrowsInvalidOperationException()
    {
        // Arrange
        var path = CreateBareTemplateReleaseNotesFile();
        var updater = CreateUpdater();
        var original = Entries(("Bugfixes", "Fixed the original bug.", 10));
        updater.Publish(path, original, [], "2.0.0", false);
        var replacement = Entries(("Bugfixes", "Fixed the replacement bug.", 11));

        // Act
        // Assert
        Assert.Throws<InvalidOperationException>(() =>
            updater.Publish(path, replacement, [], "2.0.0", false)
        );
    }

    [Fact]
    public void Publish_MissingTemplateMarker_ThrowsInvalidDataException()
    {
        // Arrange
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, $"{Guid.NewGuid():N}.md");
        File.WriteAllText(path, """
                               # Release notes

                               ## 1.0.0

                               ### Bugfixes

                               * Old fix.
                               """);
        var updater = CreateUpdater();
        var entries = Entries(("Bugfixes", "Fixed the bug.", 10));

        // Act
        // Assert
        Assert.Throws<InvalidDataException>(() =>
            updater.Publish(path, entries, [], "2.0.0", false)
        );
    }

    [Fact]
    public void Publish_DuplicateMessageFromKeptAndRevertedPullRequests_WritesMessageOnce()
    {
        // Arrange
        var path = CreateBareTemplateReleaseNotesFile();
        var updater = CreateUpdater();
        var entries = Entries(
            ("Bugfixes", "Fixed a bug.", 10),
            ("Bugfixes", "Fixed a bug.", 11)
        );

        // Act
        updater.Publish(path, entries, [10], "2.0.0", false);
        var updated = File.ReadAllText(path);

        // Assert
        Assert.Equal(1, updated.Split("* Fixed a bug.").Length - 1);
        Assert.Contains("Fixed a bug.", updated);
    }

    [Fact]
    public void Publish_MultipleVersions_InsertsNewestAboveOlderReleases()
    {
        // Arrange
        var path = CreateBareTemplateReleaseNotesFile();
        var updater = CreateUpdater();
        var note = Entries(("Bugfixes", "Fixed a released bug.", 10));

        // Act
        updater.Publish(path, note, [], "2.0.0", false);
        var afterFirstPublish = File.ReadAllText(path);
        updater.Publish(path, note, [], "3.0.0", false);
        var afterUpdate = File.ReadAllText(path);

        // Assert
        Assert.Contains("## 2.0.0", afterFirstPublish);
        var templateEnd = afterFirstPublish.IndexOf("END TEMPLATE-->", StringComparison.Ordinal);
        Assert.True(templateEnd < afterFirstPublish.IndexOf("## 2.0.0", StringComparison.Ordinal));
        Assert.True(
            afterUpdate.IndexOf("## 3.0.0", StringComparison.Ordinal)
            < afterUpdate.IndexOf("## 2.0.0", StringComparison.Ordinal)
        );
        Assert.Equal(2, afterUpdate.Split("* Fixed a released bug.").Length - 1);
    }

    [Fact]
    public void Publish_RevertedPullRequest_ExcludesItsChanges()
    {
        // Arrange
        var path = CreateBareTemplateReleaseNotesFile();
        var manager = CreateUpdater();
        var entries = Entries(
            ("Bugfixes", "Fixed by the reverted pull request.", 10),
            ("Bugfixes", "Fixed by the kept pull request.", 11)
        );

        // Act
        manager.Publish(path, entries, [10], "2.0.0", false);
        var updated = File.ReadAllText(path);

        // Assert
        Assert.DoesNotContain("Fixed by the reverted pull request.", updated);
        Assert.Contains("Fixed by the kept pull request.", updated);
    }

    [Fact]
    public void Publish_MiddleVersionWithOverwrite_ReplacesOnlyThatVersion()
    {
        // Arrange
        var path = CreateBareTemplateReleaseNotesFile();
        var manager = CreateUpdater();
        manager.Publish(path, Entries(("Bugfixes", "Fixed the first bug.", 10)), [], "2.0.0", false);
        manager.Publish(path, Entries(("Bugfixes", "Fixed the second bug.", 11)), [], "3.0.0", false);
        manager.Publish(path, Entries(("Bugfixes", "Fixed the third bug.", 12)), [], "4.0.0", false);
        var replacement = Entries(("Bugfixes", "Fixed the replacement bug.", 13));

        // Act
        manager.Publish(path, replacement, [], "3.0.0", true);
        var updated = File.ReadAllText(path);

        // Assert
        Assert.Contains("Fixed the first bug.", updated);
        Assert.DoesNotContain("Fixed the second bug.", updated);
        Assert.Contains("Fixed the replacement bug.", updated);
        Assert.Contains("Fixed the third bug.", updated);
        Assert.Single(Regex.Matches(updated, @"(?m)^## 3\.0\.0\r?$"));
        Assert.True(
            updated.IndexOf("## 4.0.0", StringComparison.Ordinal)
            < updated.IndexOf("## 3.0.0", StringComparison.Ordinal)
            && updated.IndexOf("## 3.0.0", StringComparison.Ordinal)
            < updated.IndexOf("## 2.0.0", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void Publish_MultipleEntries_OrdersMessagesByMergeTime()
    {
        // Arrange
        var path = CreateBareTemplateReleaseNotesFile();
        var manager = CreateUpdater();
        var entries = new Dictionary<string, List<ChangelogEntry>>
        {
            [Constants.MainCategory] =
            [
                Entry(2, "2025-01-02T00:00:00.0000000+00:00", "Fixed the later bug."),
                Entry(1, "2025-01-01T00:00:00.0000000+00:00", "Fixed the earlier bug."),
            ],
        };

        // Act
        manager.Publish(path, entries, [], "2.0.0", false);
        var updated = File.ReadAllText(path);

        // Assert
        Assert.True(
            updated.IndexOf("Fixed the earlier bug.", StringComparison.Ordinal)
            < updated.IndexOf("Fixed the later bug.", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void Publish_RevertedEntryForNewVersion_PreservesArchivedReleaseNotes()
    {
        // Arrange
        var path = CreateBareTemplateReleaseNotesFile();
        var manager = CreateUpdater();
        var note = Entries(("Bugfixes", "Fixed an old bug.", 10));
        manager.Publish(path, note, [], "2.0.0", false);

        // Act
        manager.Publish(path, new(), [10], "3.0.0", false);
        var updated = File.ReadAllText(path);

        // Assert
        Assert.Contains("## 2.0.0", updated);
        Assert.Contains("## 3.0.0", updated);
        Assert.Contains("* Fixed an old bug.", updated);
    }

    private string CreateBareTemplateReleaseNotesFile()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, $"{Guid.NewGuid():N}.md");
        File.WriteAllText(path, """
                               # Release notes

                               <!--START TEMPLATE
                               ## vvv.v.v-suffix

                               ### Breaking changes

                               *None yet*

                               ### New features

                               *None yet*

                               ### Bugfixes

                               *None yet*

                               ### Other

                               *None yet*

                               ### Internal

                               *None yet*

                               END TEMPLATE-->
                               """);
        return path;
    }

    private static ReleaseNotesUpdater CreateUpdater()
    {
        return new ReleaseNotesUpdater(NullLogger<ReleaseNotesUpdater>.Instance);
    }

    private static Dictionary<string, List<ChangelogEntry>> Entries(
        params (string Type, string Message, int PullRequest)[] notes)
    {
        return notes
            .GroupBy(note => note.PullRequest)
            .Select(group => new ChangelogEntry
            {
                Number = group.Key,
                Url = $"https://example/pull/{group.Key}",
                Author = "Test",
                Time = DateTimeOffset.UnixEpoch.ToString("O"),
                Changes = group
                    .Select(note => new ChangeDescription(note.Type, note.Message))
                    .ToList(),
            })
            .GroupBy(_ => Constants.MainCategory)
            .ToDictionary(
                group => group.Key,
                group => group.ToList()
            );
    }

    private static ChangelogEntry Entry(int pullRequest, string time, params string[] messages)
    {
        return new ChangelogEntry
        {
            Number = pullRequest,
            Url = $"https://example/pull/{pullRequest}",
            Author = "Test",
            Time = time,
            Changes = messages
                .Select(message => new ChangeDescription("Bugfixes", message))
                .ToList(),
        };
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, true);
    }
}
