using System.Diagnostics;

namespace Rask.Cli.Tests;

/// <summary>A script of one file in this repository is no project of Rask's, and gets nothing of Rask's build.</summary>
public sealed class SingleFileScriptTests
{
    // The site's build runs this one. It stands above folders of TypeScript, which Rask's build compiled for it with a
    // task that a clean clone had not built yet: the site's tests failed, or not, by which project came first.
    [Theory]
    [InlineData("scripts/changelog.cs")]
    [InlineData("scripts/docs/pages.cs")]
    public async Task A_script_the_sites_build_runs_has_none_of_the_repositorys_targets(string script)
    {
        using var process = Process.Start(new ProcessStartInfo("dotnet", ["build", script, "-getProperty:ImportDirectoryBuildTargets", "-getItem:AdditionalFiles"])
        {
            WorkingDirectory = CliBuildE2E.FindRepoRoot(),
            RedirectStandardOutput = true,
        })!;
        var said = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.True(process.ExitCode == 0, said);
        Assert.Contains("\"ImportDirectoryBuildTargets\": \"false\"", said, StringComparison.Ordinal);
        Assert.DoesNotContain("Rask.Core", said, StringComparison.Ordinal);
    }
}
