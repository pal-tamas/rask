using Microsoft.Playwright;

namespace Rask.Testing;

/// <summary>What a failed journey leaves behind: its step, its console, each page's screenshot and HTML, and the traces.</summary>
internal static class JourneyArtifacts
{
    /// <summary>Writes it all under <c>TestResults/E2E/&lt;journey&gt;</c> at the repository's root.</summary>
    /// <returns>The folder.</returns>
    public static async Task<string> Keep(
        string journey, string step, List<string> met, List<string> console, List<IPage> pages, List<IBrowserContext> traced)
    {
        var folder = Folder(journey);
        await File.WriteAllTextAsync(Path.Combine(folder, "step.txt"), string.Join("\n", met.Prepend(step)) + "\n").ConfigureAwait(false);
        await File.WriteAllLinesAsync(Path.Combine(folder, "console.txt"), console).ConfigureAwait(false);
        var open = pages.Where(page => !page.IsClosed).ToList();
        for (var at = 0; at < open.Count; at++)
        {
            var page = open[at];
            var name = Path.Combine(folder, $"page-{at + 1}");
            await BestEffort(() => page.ScreenshotAsync(new() { Path = name + ".png", FullPage = true })).ConfigureAwait(false);
            await BestEffort(async () => await File.WriteAllTextAsync(name + ".html", $"<!-- {page.Url} -->\n{await page.ContentAsync().ConfigureAwait(false)}")
                .ConfigureAwait(false)).ConfigureAwait(false);
        }

        for (var at = 0; at < traced.Count; at++)
        {
            var context = traced[at];
            var path = Path.Combine(folder, $"trace-{at + 1}.zip");
            await BestEffort(() => context.Tracing.StopAsync(new() { Path = path })).ConfigureAwait(false);
        }

        return folder;
    }

    /// <summary>
    ///     Keeps what can be kept: the failure being told may have closed or crashed the page, and the step's own error is what
    ///     the run reports.
    /// </summary>
    public static async Task BestEffort(Func<Task> keep)
    {
        try
        {
            await keep().ConfigureAwait(false);
        }
        catch (PlaywrightException)
        {
            // closed already
        }
        catch (IOException)
        {
            // the folder is not writable: the failure is still reported
        }
    }

    /// <summary>
    ///     <c>TestResults/E2E/&lt;journey&gt;</c> under the repository's root — the nearest folder up from the test's build
    ///     that holds a solution (<c>*.slnx</c>, <c>*.sln</c>) or <c>.git</c> — or under the build's own folder outside one.
    /// </summary>
    internal static string Folder(string journey)
    {
        var safe = string.Concat(journey.Select(letter => char.IsLetterOrDigit(letter) || letter is '_' or '-' or '.' ? letter : '_'));
        return Directory.CreateDirectory(Path.Combine(Root(), "TestResults", "E2E", safe)).FullName;
    }

    private static string Root()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (folder.EnumerateFiles("*.slnx").Any() || folder.EnumerateFiles("*.sln").Any()
                || Directory.Exists(Path.Combine(folder.FullName, ".git")) || File.Exists(Path.Combine(folder.FullName, ".git")))
            {
                return folder.FullName;
            }
        }

        return AppContext.BaseDirectory;
    }
}
