namespace Rask;

/// <summary>
/// How a browser app differs from a default one.
/// </summary>
/// <remarks>
/// <para>
/// Every battery <c>Rask.Wasm</c> brings is on, so an app that configures nothing
/// is a complete app. What is written here is the exceptions.
/// </para>
/// <para>
/// <b>The browser set is smaller than the server's, and deliberately so.</b> The data batteries —
/// <c>Rask.Data</c> and <c>Rask.Jobs</c> — both need EF Core, and EF Core survives
/// the trimmer in a browser build only with its assemblies rooted, about 2 MB brotli. Shipping them by
/// default would charge every visitor that on first load, including apps with no database at all. A
/// local-first app references those two itself, and roots EF Core knowingly.
/// </para>
/// </remarks>
public sealed class RaskWasmOptions
{
    /// <summary>
    /// The Web Worker that runs <c>[OffThread]</c> methods beside the page:
    /// <c>c.OffThread.Warm = true</c> starts it at boot rather than at the first one.
    /// </summary>
    public OffThreadOptions OffThread { get; } = new();

    /// <summary>
    /// How long a handler's work is waited for before the page is shown. <see cref="TimeSpan.Zero"/> disables the
    /// wait. Default 150&#160;milliseconds.
    /// </summary>
    /// <remarks>
    /// Nothing changes on screen until the handler has answered: what it sets between its awaits is not painted
    /// while it runs, and the render after it waits for the reads its change started, so a page change arrives in
    /// one paint. Spending the budget cancels nothing: the page is shown as it stands at that moment, the rest
    /// follows when it arrives, and the pressed control stays busy until it has. A handler with nothing to wait
    /// for is answered at once. The server host's twin is <c>Rask:Server:HandlerQuiescenceTimeout</c>.
    /// </remarks>
    public TimeSpan HandlerQuiescenceTimeout { get; set; } = TimeSpan.FromMilliseconds(150);
}
