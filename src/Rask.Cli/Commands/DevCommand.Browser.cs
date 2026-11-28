using System.Diagnostics;
using static Rask.Cli.Commands.DotnetWatchInvocation;

namespace Rask.Cli.Commands;

internal sealed partial class DevCommand
{
    // Which URL, if any, we should open ourselves. Null when nobody should, and null when watch is
    // already going to — the two reasons are spelled out at the branches below.
    internal string? ResolveBrowserOpen(DevTarget target, bool open, bool noOpen, string? urls, string? devHostUrl = null)
    {
        if (noOpen)
        {
            return null;
        }

        // A dev host opens without being asked. `--open` is opt-in on a plain localhost run because the
        // URL there is a guess — a port out of a launch profile that may not be the one you want. The
        // `.test` name is not a guess: we set the machine up for it, we issued the certificate that
        // covers it, and nothing else on the machine answers to it. Making you pass a flag to reach the
        // address the command just spent a password configuring is the wrong default.
        if (!open && devHostUrl is null)
        {
            return null;
        }

        if (target.ProfileLaunchesBrowser)
        {
            // dotnet watch honours launchBrowser itself and neither .NET 10 nor 11 ships an environment
            // variable to suppress it (only DOTNET_WATCH_SUPPRESS_EMOJIS), so opening as well is the one
            // thing we must not do — it would produce two tabs every single run.
            Console.WriteLine(
                devHostUrl is null
                    ? "launchSettings.json already opens a browser for this profile — skipping --open. " +
                      "Set \"launchBrowser\": false there to change that."
                    : $"launchSettings.json opens this profile's own URL, so {devHostUrl} is not what you will land on. " +
                      "Set \"launchBrowser\": false there to open the name instead.",
                ConsoleStyle.Dim);
            return null;
        }

        var url = devHostUrl ?? FirstUrl(urls) ?? target.LaunchUrl;
        if (url is null)
        {
            Console.WriteLine("--open: no URL to open (no launch profile and no --urls).", ConsoleStyle.Dim);
        }

        return url;
    }

    private async Task OpenWhenListeningAsync(string url, CancellationToken cancellationToken)
    {
        // Poll until something answers, then open exactly once. Never fails the run.
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var started = Stopwatch.GetTimestamp();

        while (Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(30) && !cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var response = await http.GetAsync(url, cancellationToken).ConfigureAwait(false);
                if ((int)response.StatusCode < 500)
                {
                    await _browser.TryOpenAsync(url, cancellationToken).ConfigureAwait(false);
                    return;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
                // Not listening yet, or too slow to answer within the poll's timeout.
            }

            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(400), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
