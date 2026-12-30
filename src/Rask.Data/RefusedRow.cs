
namespace Rask.Data;

/// <summary>
/// A row <c>X.Import</c> set aside, or one <c>X.Create(rows)</c> or <c>X.Step(ids, …)</c> was refused for
/// (<see cref="RowsRefused{TRow}" />): where it stood, what it was, and why it was refused.
/// </summary>
/// <typeparam name="TRow">The rows given.</typeparam>
/// <param name="Index">
/// Its position among the rows given, from 0 — the line a reader is told to fix is this plus the header.
/// </param>
/// <param name="Row">The row as given.</param>
/// <param name="Refusal">
/// What refused it: its factory, a value object's rules, the aggregate's <c>Saving()</c> or <c>Creating()</c>, a unique
/// index — or the row itself: gone, not to be changed now, not the caller's to change.
/// </param>
public sealed record RefusedRow<TRow>(int Index, TRow Row, IRefusal Refusal);
