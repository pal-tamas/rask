namespace Rask.Core.Live;

/// <summary>What a piece of work a server render waits on is, so a render that gives up on it can name it.</summary>
internal enum PendingKind
{
    /// <summary>A component's <c>OnMount</c> or <c>OnUpdated</c>, still running.</summary>
    Hook,

    /// <summary>A <c>Query(…)</c>'s read, with nothing yet to show.</summary>
    Read,
}
