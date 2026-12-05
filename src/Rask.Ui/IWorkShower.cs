namespace Rask;

/// <summary>A component that shows the signed-in user's work — the bell or the list — as the feed reads it for.</summary>
internal interface IWorkShower
{
    /// <summary>One lane's work, or null for all of it.</summary>
    string? Lane { get; }

    /// <summary>The component itself, whose query the rows are.</summary>
    Component Self { get; }

    /// <summary>Cancelled when the component goes: the rows stop being read again on the board's poll.</summary>
    CancellationToken Lifetime { get; }
}
