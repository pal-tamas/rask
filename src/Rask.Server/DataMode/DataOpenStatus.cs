namespace Rask.Server.DataMode;

/// <summary>What opening a channel came to.</summary>
internal enum DataOpenStatus
{
    /// <summary>The channel is attached; answer <c>ready</c>.</summary>
    Ready,

    /// <summary>Not the app's own page (W7): refused, with nothing said about why.</summary>
    Refused,

    /// <summary>The page was built against another contract: answer <c>rebuild</c> and run nothing.</summary>
    Rebuild,

    /// <summary>
    ///     The host is at <c>MaxSessions</c> — a data channel counts as a live session — or is draining: no channel.
    /// </summary>
    Full,
}
