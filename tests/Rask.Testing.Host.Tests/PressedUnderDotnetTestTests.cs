using System.Diagnostics;
using System.Reflection;
using Rask.Testing.Fixture.App;

namespace Rask.Testing.Host.Tests;

/// <summary>The record another project reads, as a project leaves it when <c>dotnet test</c> runs it and collects its coverage.</summary>
public sealed class PressedUnderDotnetTestTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("rask-dotnet-test").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // The collector rewrites the app's own file and its symbols where they lie, so the run is of a copy.
    [Fact]
    public async Task A_measured_run_leaves_its_record_where_the_next_project_looks_for_it()
    {
        var (built, temp) = (Path.Combine(_folder, "bin"), Path.Combine(_folder, "tmp"));
        Directory.CreateDirectory(temp);
        Copy(AppContext.BaseDirectory, built);
        const string Project = "Rask.Testing.Host.Tests";
        List<string> arguments =
        [
            "test", Path.Combine(built, Project + ".dll"), "--filter", $"FullyQualifiedName~{nameof(PressedTests)}.{nameof(PressedTests.A_page_visited_in_the_booted_app_lists_what_it_drew_by_its_file)}",
            "--results-directory", Path.Combine(_folder, "results"), "--test-adapter-path", Collector(), "--collect", "XPlat Code Coverage",
            "--", "DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Include=[Rask.Testing.Fixture.App]*",
        ];

        var said = await Run(arguments, temp);

        var coverage = Assert.Single(Directory.EnumerateFiles(Path.Combine(_folder, "results"), "coverage.*", SearchOption.AllDirectories));
        Assert.Contains("RosterPage", await File.ReadAllTextAsync(coverage, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        var record = Path.GetRelativePath(Path.GetTempPath(), PressedRecords.FileOf(typeof(App).Assembly, Project));
        Assert.True(File.Exists(Path.Combine(temp, record)), $"No {record}, but: {string.Join(", ", Directory.EnumerateFiles(temp, "*.txt", SearchOption.AllDirectories))}\n{said}");
        Assert.Contains("RosterPage", await File.ReadAllTextAsync(Path.Combine(temp, record), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    private static string Collector() => Directory.EnumerateFiles(
        Path.Combine(typeof(PressedUnderDotnetTestTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(static said => said.Key is "CoverletCollector").Value!, "build"),
        "coverlet.collector.dll", SearchOption.AllDirectories).Select(static file => Path.GetDirectoryName(file)!).First();

    private static async Task<string> Run(List<string> arguments, string temp)
    {
        var start = new ProcessStartInfo("dotnet", arguments) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var name in new[] { "TMPDIR", "TEMP", "TMP" })
        {
            start.Environment[name] = temp;
        }

        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        var said = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.True(process.ExitCode == 0, said + await errors);
        return said;
    }

    private static void Copy(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }
}
