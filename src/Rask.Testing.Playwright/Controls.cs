using Microsoft.Playwright;

namespace Rask.Testing;

/// <summary>What a journey does on a Rask page beyond a click and a fill: a box ticked, a question answered, a line read, a file downloaded.</summary>
public static class Controls
{
    /// <summary>
    ///     Ticks or unticks a kit checkbox or radio: its native input sits out of sight inside the label that draws it, so
    ///     the click a reader's press makes is given to the input itself.
    /// </summary>
    /// <param name="box">The checkbox: <c>page.GetByLabel("Agreed")</c>.</param>
    /// <returns>A task that completes once the click is given.</returns>
    public static Task Tick(ILocator box)
    {
        ArgumentNullException.ThrowIfNull(box);
        return box.DispatchEventAsync("click");
    }

    /// <summary>
    ///     Says yes to the open question: a <c>Ui.AlertDialog</c>'s <c>Ui.AlertDialogAction</c>, or the button keyed <c>yes</c>
    ///     of a dialog of the page's own.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>A task that completes once yes is pressed.</returns>
    public static Task Answer(IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.Locator("dialog[open] :is([data-rask-key=yes], [data-slot=alert-dialog-action])").Last.ClickAsync();
    }

    /// <summary>Presses the open question's button saying <paramref name="answer" />: <c>await Controls.Answer(page, "No");</c>.</summary>
    /// <param name="page">The page.</param>
    /// <param name="answer">What the button says.</param>
    /// <returns>A task that completes once the button is pressed.</returns>
    public static Task Answer(IPage page, string answer)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentException.ThrowIfNullOrWhiteSpace(answer);
        return page.Locator("dialog[open]").Last.GetByRole(AriaRole.Button, new() { Name = answer, Exact = true }).ClickAsync();
    }

    /// <summary>
    ///     Waits until <paramref name="text" /> is shown — a toast, a callout, a line a live card added; an earlier one's same
    ///     words left hidden among the notices do not count.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="text">Text a visible element holds.</param>
    /// <returns>A task that completes once it is shown.</returns>
    /// <exception cref="TimeoutException">It was not shown within the page's default timeout.</exception>
    public static Task Said(IPage page, string text)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        return page.GetByText(text).Filter(new() { Visible = true }).First.WaitForAsync();
    }

    /// <summary>The file <paramref name="press" /> hands the browser: its name and its bytes.</summary>
    /// <param name="page">The page.</param>
    /// <param name="press">What starts the download: <c>() => page.GetByText("Export").ClickAsync()</c>.</param>
    /// <returns>The file's suggested name and its contents.</returns>
    public static async Task<(string Name, byte[] Bytes)> Download(IPage page, Func<Task> press)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(press);
        var download = await page.RunAndWaitForDownloadAsync(press).ConfigureAwait(false);
        var path = await download.PathAsync().ConfigureAwait(false);
        return (download.SuggestedFilename, await File.ReadAllBytesAsync(path).ConfigureAwait(false));
    }
}
