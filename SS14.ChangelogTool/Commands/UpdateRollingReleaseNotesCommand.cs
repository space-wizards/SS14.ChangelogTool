using System.CommandLine;
using System.Text.RegularExpressions;
using SS14.ChangelogTool.Services;

namespace SS14.ChangelogTool.Commands;

public sealed partial class UpdateRollingReleaseNotesCommand : Command
{
    [GeneratedRegex(@"^\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.-]+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex VersionRegex();

    public UpdateRollingReleaseNotesCommand(
        ChangelogGeneratorService changelogGenerator,
        ReleaseNotesUpdater releaseNotesUpdater
    ) : base("update-release-notes", "Collects notes, updates rolling format release notes file")
    {
        var sinceShaOption = new Option<string>("--sha", "-s")
        {
            Description = "Reference sha from which merged pull requests should be collected.",
            Required = true,
        };
        var releaseNotesPathOption = new Option<string>("--release-notes-path", "-r")
        {
            Description = "Path to the release notes file. It is expected to have pre-defined fixed format, please look at documentation for specifics.",
            Required = true,
        };
        releaseNotesPathOption.Validators.Add(result =>
        {
            var path = result.GetValueOrDefault<string>();
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                result.AddError($"Release notes file does not exist: '{path}'.");
        });
        var versionOption = new Option<string>("--version", "-v")
        {
            Description = "Version under which the collected Master notes should be archived.",
            Required = true,
        };
        versionOption.Validators.Add(result =>
        {
            var version = result.GetValueOrDefault<string>();
            if (!string.IsNullOrWhiteSpace(version) && !VersionRegex().IsMatch(version))
                result.AddError("Version must use the format x.y.z with an optional prerelease suffix.");
        });
        var overwriteOption = new Option<bool>("--overwrite", "-o")
        {
            Description = "Overwrite existing version entry in release notes? Or throw error if we meet version that we are trying to write.",
            Required = false
        };

        Options.Add(sinceShaOption);
        Options.Add(releaseNotesPathOption);
        Options.Add(versionOption);
        Options.Add(overwriteOption);

        SetAction(async parseResult =>
        {
            var sinceSha = parseResult.GetValue(sinceShaOption)!;
            var releaseNotesPath = parseResult.GetValue(releaseNotesPathOption)!;
            var version = parseResult.GetValue(versionOption)!;
            var overwrite = parseResult.GetValue(overwriteOption)!;
            return await changelogGenerator.TryGenerate(
                _ => sinceSha,
                (changelogs, reverted) => releaseNotesUpdater.Publish(
                    releaseNotesPath,
                    changelogs,
                    reverted,
                    version,
                    overwrite
                )
            ) ? 0 : 1;
        });
    }
}
