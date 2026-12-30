using System.Text.RegularExpressions;
using Rask.Cli.Commands;
using Rask.Cli.Scaffolding;
using Rask.Cli.Templates;

namespace Rask.Cli.E2E.Tests;

/// <summary>
///     Walks the tutorial the way a reader does: scaffold, then add each chapter's files to the app and its tests, build after each
///     chapter, and run the tests at the end.
/// </summary>
/// <remarks>
///     The chapters are folders of <c>tests/Rask.Tutorial.Tests</c>, which builds them against the framework's projects. Here they meet
///     what only a real app has: the packages, the scaffold's own usings and account, strict mode, and an app and its tests that are two
///     projects. Opt-in with the rest of the build gates (<c>RASK_CLI_BUILD_E2E=1</c>), because it packs the framework.
/// </remarks>
public sealed partial class TutorialChapterBuildE2ETests
{
    [Fact]
    public async Task The_tutorial_builds_and_its_tests_pass_when_you_type_it_in()
    {
        Assert.SkipUnless(CliBuildE2E.Enabled, CliBuildE2E.SkipReason);

        var (feed, version) = await CliBuildE2E.LocalFeed.Value;
        var temp = Path.Combine(Path.GetTempPath(), "rask-tutorial-e2e", Guid.NewGuid().ToString("N"));
        var projectDir = Path.Combine(temp, "Shop");

        try
        {
            var fs = new SystemFileSystem();

            // Chapter 1: rask new Shop, every battery, and the Shop.Tests project beside the app.
            var scaffold = ProjectGenerator.GenerateServer(
                projectDir, "Shop",
                BatterySelection.ToBatteries(TemplateCatalog.Default, []), version);
            foreach (var file in scaffold.Files)
            {
                fs.CreateDirectory(Path.GetDirectoryName(file.Path)!);
                fs.WriteAllText(file.Path, file.Content);
            }

            CliBuildE2E.WriteNuGetConfig(fs, projectDir, feed);

            var testsCsproj = Path.Combine(projectDir, "Shop.Tests", "Shop.Tests.csproj");
            Assert.True(File.Exists(testsCsproj), "rask new no longer writes Shop.Tests, which every chapter writes its tests into.");

            // The chapters by their numbers, then the lessons without one. bin and obj hold no lesson.
            foreach (var lesson in Directory.EnumerateDirectories(Lessons())
                         .Where(static d => Path.GetFileName(d) is not ("bin" or "obj")).Order(StringComparer.Ordinal))
            {
                if (Type(fs, lesson, projectDir) > 0)
                {
                    await Build(testsCsproj, Path.GetFileName(lesson));
                }
            }

            // And what every chapter proved, on SQLite in memory: the tests the reader typed in pass.
            var (exit, output) = await CliBuildE2E.RunDotnet($"test \"{testsCsproj}\" --no-build");
            Assert.True(
                exit == 0,
                "The tutorial's tests, typed in as written, do not pass. Every rule a chapter proves has to hold.\n"
                + string.Join('\n', output.Split('\n').Where(Failing).Take(40)));
        }
        finally
        {
            CliBuildE2E.TryDeleteDirectory(temp);
        }
    }

    /// <summary>Writes a lesson's files where their namespaces say, without the text between their parts; how many had code.</summary>
    private static int Type(SystemFileSystem fs, string lesson, string projectDir)
    {
        var typed = 0;
        foreach (var file in Directory.EnumerateFiles(lesson, "*.cs"))
        {
            var code = LessonText().Replace(File.ReadAllText(file).ReplaceLineEndings("\n"), "").TrimStart('\n');
            if (code.Length == 0)
            {
                continue;
            }

            var space = ShopNamespace().Match(code).Groups["space"].Value.Split('.');
            Assert.True(space[0].Length > 0, $"{file} has no namespace under Shop, so nobody knows where to put it.");
            var directory = Path.Combine([projectDir, space[0] == "Tests" ? "Shop.Tests" : space[0], .. space.Skip(1)]);
            fs.CreateDirectory(directory);
            fs.WriteAllText(Path.Combine(directory, Path.GetFileName(file)), code);
            typed++;
        }

        return typed;
    }

    private static async Task Build(string csproj, string lesson)
    {
        var (exit, output) = await CliBuildE2E.RunDotnet($"build \"{csproj}\" -warnaserror -m:1");
        Assert.True(
            exit == 0,
            $"The lesson {lesson} does not compile when typed in as written. Every snippet a reader "
            + $"copies has to build.{CliBuildE2E.Diagnostics(output)}");
    }

    // A line of `dotnet test` output that says what failed and why.
    private static bool Failing(string line) =>
        line.Contains("Failed ", StringComparison.Ordinal)
        || line.Contains("Error Message", StringComparison.Ordinal)
        || line.Contains("Exception", StringComparison.Ordinal);

    private static string Lessons() => Path.Combine(Root(), "tests", "Rask.Tutorial.Tests");

    private static string Root()
    {
        for (var dir = AppContext.BaseDirectory; dir is not null; dir = Path.GetDirectoryName(dir))
        {
            if (File.Exists(Path.Combine(dir, "Rask.slnx")))
            {
                return dir;
            }
        }

        throw new InvalidOperationException("Could not locate the repo root (Rask.slnx).");
    }

    [GeneratedRegex(@"^namespace Shop\.(?<space>[\w.]+);", RegexOptions.Multiline)]
    private static partial Regex ShopNamespace();

    [GeneratedRegex(@"^/\*\n.*?^\*/\n", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex LessonText();
}
