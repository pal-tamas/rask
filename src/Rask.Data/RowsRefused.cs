using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     What <c>X.Create(rows)</c> and <c>X.Step(ids, …)</c> throw when rows are refused: which ones, and why each. Nothing was saved.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="Rows" /> holds every row a rule asked in memory refuses — its draft's own rules, a value object, the
///         opener, <c>Saving()</c> and <c>Creating()</c> — and every reference to a row that is not there in the tenant. What
///         only the database refuses, a unique index or a foreign key, is asked once every row passed those: a taken unique
///         value names every row that holds one, a foreign key the rows of the statement the database refused.
///     </para>
///     <para>
///         A step on many tries each row, whichever refusal the one before met — a rule's, a stale version's, the database's. SQL
///         Server alone ends the transaction with the first row it refuses itself, so there <see cref="Rows" /> holds the rows
///         up to that one, and those after it were not tried.
///     </para>
///     <para>
///         <see cref="UnprocessableContent.Failures" /> says them all, each field under its row as a form names a list's:
///         <c>[17].Number</c>; a failure about a row as a whole is under <c>[17]</c>. <see cref="Message" />, for the log,
///         says the rows too.
///     </para>
///     <code>
///     catch (RowsRefused&lt;Invoice.FromFile&gt; refused)
///     {
///         foreach (var row in refused.Rows) Say($"Line {row.Index + 2}: {row.Refusal.Sentence}");   // the header is line 1
///     }
///     </code>
/// </remarks>
/// <typeparam name="TRow">The rows given.</typeparam>
#pragma warning disable CA1710 // named by what it says, as every refusal is (UnprocessableContent)
#pragma warning disable RCS1194 // a refusal is built from the rows it is about, never from a bare message
#pragma warning disable S3376 // named by what it says, as every refusal is (UnprocessableContent)
public sealed class RowsRefused<TRow> : UnprocessableContent
#pragma warning restore S3376
#pragma warning restore RCS1194
#pragma warning restore CA1710
{
    // A load of thousands that is wrong in every line still logs one readable line.
    private const int Logged = 10;

    internal RowsRefused(IReadOnlyList<RefusedRow<TRow>> rows, Exception? innerException = null)
        : base([.. rows.SelectMany(static row => row.Refusal.Failures.Select(failure => RowFields.Under(row.Index, failure)))],
            innerException ?? (rows.Count > 0 ? rows[0].Refusal as Exception : null)) =>
        Rows = rows;

    /// <summary>The rows refused, in the order given: where each stood, the row, and what refused it.</summary>
    public IReadOnlyList<RefusedRow<TRow>> Rows { get; }

    /// <inheritdoc />
    internal override bool Reread => Rows.Any(static row => row.Refusal is Stale { Reread: true });

    /// <inheritdoc />
    public override string Sentence => RefusalSentences.Said(Failures, "");

    /// <summary>Which rows were refused and why, for the log: <c>Row 17: That number is taken.</c></summary>
    public override string Message =>
        string.Join(" ", Rows.Take(Logged).Select(static row => string.Create(
            System.Globalization.CultureInfo.InvariantCulture, $"Row {row.Index}: {row.Refusal.Sentence}"))) +
        (Rows.Count > Logged ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $" … and {Rows.Count - Logged} more.") : "");
}
