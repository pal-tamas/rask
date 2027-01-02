namespace Rask.Data;

/// <summary>
///     One row's opener in <c>X.Create(rows)</c>: run up to where it would save, held there until the whole set is saved in
///     one go, then let run to its end — so what an opener does after its base <c>Create</c> finds the aggregate saved, as
///     it does for a single row.
/// </summary>
internal abstract class RowTurn
{
    // The row whose opener the flow is in; set inside the turn's own async flow, so it ends with it.
    private static readonly AsyncLocal<RowTurn?> InFlight = new();

    /// <summary>The row whose opener is running in this flow, or <see langword="null" /> outside <c>X.Create(rows)</c>.</summary>
    internal static RowTurn? Current => InFlight.Value;

    /// <summary>Whether the row is saved on its own, as its opener comes to it.</summary>
    protected bool Alone { get; private set; }

    /// <summary>
    ///     The opener is about to take a lock nobody else may hold (<c>Db.Lock</c>). Held at its save it would keep the next
    ///     row's opener from ever getting it, so this row is saved on its own, inside the same transaction.
    /// </summary>
    internal void SavesAlone() => Alone = true;

    /// <summary>Makes this the turn of the calling flow. Not async, so the change holds for its caller.</summary>
    protected void Enter() => InFlight.Value = this;
}
