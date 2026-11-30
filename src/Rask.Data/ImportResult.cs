namespace Rask.Data;

/// <summary>What <c>X.Import</c> wrote, and what it set aside.</summary>
/// <typeparam name="TRow">The rows imported.</typeparam>
public sealed class ImportResult<TRow>
{
    internal ImportResult(int inserted, IReadOnlyList<RefusedRow<TRow>> failures) =>
        (Inserted, Failures) = (inserted, failures);

    /// <summary>How many rows were saved as new aggregates.</summary>
    public int Inserted { get; }

    /// <summary>
    ///     The rows refused and set aside, in the order given — always empty unless <see cref="ImportOptions.OnInvalid" />
    ///     is <see cref="ImportFailure.Collect" />.
    /// </summary>
    public IReadOnlyList<RefusedRow<TRow>> Failures { get; }
}
