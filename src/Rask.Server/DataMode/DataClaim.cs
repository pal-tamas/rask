namespace Rask.Server.DataMode;

/// <summary>What claiming a write's key came to: its answer, and the entry when the claimer now owns it.</summary>
/// <param name="Answer">The answer the key already has or is still working out; for a new entry, the owner's.</param>
/// <param name="Owned">
///     Not null when the entry is new and the claimer owns it: it sets the answer, or
///     <see cref="DataReplayCache.Forget" />s the entry.
/// </param>
internal readonly record struct DataClaim(Task<DataReply?> Answer, TaskCompletionSource<DataReply?>? Owned);
