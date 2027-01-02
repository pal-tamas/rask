namespace Rask.Wasm.DataMode;

/// <summary>What a page's data channel is opened with.</summary>
/// <param name="Contract">The contract the page was built against; the server tells a page with another one to rebuild.</param>
/// <param name="Proof">The page cookie, echoed in the hello: the own-page proof. Read at each hello.</param>
/// <param name="Rebuild">The server answers another contract: the page has to load the new build.</param>
internal sealed record DataChannelOptions(string Contract, Func<string?> Proof, Action<string> Rebuild)
{
    /// <summary>A fresh key for a write; a random UUID unless given.</summary>
    public Func<string> NewKey { get; init; } = static () => Guid.NewGuid().ToString();

    /// <summary>The largest frame the page wants, in characters; a larger reply comes in parts. Null: the server's.</summary>
    public int? Limit { get; init; }
}
