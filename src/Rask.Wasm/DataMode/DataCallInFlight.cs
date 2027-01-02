namespace Rask.Wasm.DataMode;

/// <summary>One data call in flight: its id, the answer to wait for, and the way to stop waiting.</summary>
/// <param name="id">The call's id on the channel.</param>
/// <param name="answer">What the call answers.</param>
/// <param name="cancel">The channel's cancel of a call by id.</param>
internal sealed class DataCallInFlight(long id, Task<DataAnswer> answer, Action<long> cancel)
{
    /// <summary>The call's id on the channel, the same on every connection it is sent on.</summary>
    public long Id { get; } = id;

    /// <summary>What the call answers; <see cref="DataAnswer.Cancelled" /> once <see cref="Cancel" /> ran first.</summary>
    public Task<DataAnswer> Answer { get; } = answer;

    /// <summary>
    ///     Stops waiting: the server is told, the call is not sent again, and <see cref="Answer" /> is
    ///     <see cref="DataAnswer.Cancelled" />. A second cancel, or one after the answer, does nothing.
    /// </summary>
    public void Cancel() => cancel(Id);
}
