namespace Rask.Pdf;

/// <summary>How the app's Chromium is found and how hard it may be worked; bound from <c>Rask:Pdf</c>.</summary>
/// <settings section="Rask:Pdf" page="pdf" says="the browser that prints a PDF" />
internal sealed class ChromiumSettings
{
    /// <summary>
    ///     A Chromium or Google Chrome of your own. Unset, the one the build fetched, then the usual places and <c>PATH</c>.
    /// </summary>
    public string? ChromiumPath { get; set; }

    /// <summary>
    ///     Starts Chromium with <c>--no-sandbox</c>: for a container whose host refuses the sandbox. The scaffolded Dockerfile sets it.
    /// </summary>
    public bool NoSandbox { get; set; }

    /// <summary>How many documents print at once; the rest wait. A long table may take over a gigabyte of memory while it prints.</summary>
    public int MaxConcurrentPrints { get; set; } = 2;

    /// <summary>The longest document that prints; a longer one fails rather than come out cut short.</summary>
    public int MaxPages { get; set; } = 1000;

    /// <summary>How long one document may take, from loading its HTML to the last byte of the PDF.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Refuses a setting no printer could run with, naming it.</summary>
    internal void Validate()
    {
        if (MaxConcurrentPrints < 1)
        {
            throw new InvalidOperationException("Rask:Pdf:MaxConcurrentPrints must be at least 1.");
        }

        if (MaxPages < 1)
        {
            throw new InvalidOperationException("Rask:Pdf:MaxPages must be at least 1.");
        }

        if (Timeout <= TimeSpan.Zero)
        {
            throw new InvalidOperationException("Rask:Pdf:Timeout must be longer than zero.");
        }
    }
}
