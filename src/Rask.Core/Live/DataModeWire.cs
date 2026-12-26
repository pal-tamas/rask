namespace Rask.Core.Live;

/// <summary>
///     The names the data channel's two ends share: the server (<c>Rask.Server.DataMode</c>) reads them, the page's client
///     (<c>Rask.Wasm.DataMode.DataChannelClient</c>) writes them. One place, so neither end can rename one alone.
/// </summary>
/// <remarks>The frames themselves are in <c>docs/architecture/live-rendering.md</c>, "Data mode".</remarks>
internal static class DataModeWire
{
    /// <summary>The HTTP fallback's mark of a data-mode request: <c>Rask-Mode: data</c>.</summary>
    internal const string ModeHeader = "Rask-Mode";

    /// <summary>The value of <see cref="ModeHeader" />, and a socket hello's <c>mode</c>.</summary>
    internal const string Mode = "data";

    /// <summary>The channel a request names, to come back to it.</summary>
    internal const string SessionHeader = "Rask-Session";

    /// <summary>The contract a stream's page was built against.</summary>
    internal const string ContractHeader = "Rask-Contract";

    /// <summary>The largest frame a stream's page wants.</summary>
    internal const string LimitHeader = "Rask-Limit";

    /// <summary>The page cookie, echoed: the same header Rask's own inside endpoints read (<c>OwnPage.Header</c>).</summary>
    internal const string ProofHeader = "rask-page";
}
