namespace Rask.Server.DataMode;

/// <summary>How the data channel runs a call it was sent.</summary>
internal enum DataCallKind
{
    /// <summary>
    ///     Runs at once, beside every other call: a slow read holds up nothing. Sent again it runs again — a read is
    ///     safe to repeat, so nothing is remembered.
    /// </summary>
    Read,

    /// <summary>
    ///     Runs after every write the channel took before it, in the order the page sent them ("save, then delete"),
    ///     and once per key: sent again after a dropped connection, it answers what it answered.
    /// </summary>
    Write,
}
