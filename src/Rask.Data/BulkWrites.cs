using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Query;

namespace Rask.Data;

/// <summary>
///     Writes over many rows. A rule decides the new value: walk the rows and let each aggregate do it. No rule does: one statement
///     changes them all.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term>Write</term><description>What happens</description></listheader>
///         <item><term><c>.ForEach(p => p.Raise(3))</c></term><description>each is loaded, changed by its own method and saved, one after the other, however many there are</description></item>
///         <item><term><c>Product.Raise(ids, 3)</c>, <c>Product.Delete(ids)</c></term><description>a method of the aggregate on each of these, in one transaction: every one or none</description></item>
///         <item><term><c>.ExecuteUpdate(…)</c>, <c>.ExecuteDelete()</c></term><description>one statement; no method of the aggregate runs</description></item>
///         <item><term><c>Product.Create(rows)</c></term><description>makes many in one save, each by its rules</description></item>
///         <item><term><c>Product.Import(lines, line => …)</c></term><description>a long file, a batch at a time, and what it set aside</description></item>
///         <item><term><c>FindOrCreate</c>, <c>CreateOrUpdate</c></term><description>the one with this key, or a new one, also when two ask at once</description></item>
///         <item><term><c>db.BulkInsert(rows)</c></term><description>a seed or a copy of rows already checked: it asks no rule</description></item>
///     </list>
///     <para>
///         A single statement still keeps to the tenant, stamps <c>UpdatedAt</c> and tells the pages. It loads nothing, so it asks no
///         rule: on an aggregate with a <c>Saving()</c>, <c>Updating(…)</c> or <c>Deleting()</c> of its own it throws, and the message
///         names the way that asks, <c>Where(…).ForEach(…)</c>.
///     </para>
///     <para><b>The ones the reader ticked</b></para>
///     <para>
///         Every method that takes an id takes the ids of many, and so do <c>Delete</c>, <c>Archive</c> and <c>Restore</c> where the
///         aggregate opens them. One refused row refuses them all: nothing is saved, and <see cref="RowsRefused{TRow}" /> names each
///         that was refused and why. An id given twice runs once.
///     </para>
///     <para><b>Old rows</b></para>
///     <para>
///         A table that only grows says in its <c>Configure</c> what may go, and a job deletes it every night. <c>Rask:Jobs:Prune</c>
///         in <c>appsettings.json</c> changes how long and when.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Reading a list and saving it in a loop of your own. Every row is in memory at once, and a page read later may skip some.
///         <c>ForEach</c> walks by key and holds one page at a time.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.EntityFrameworkCore.Metadata.Builders;
///
/// public sealed partial record UnitPrice(decimal Value) : Number(Value, Min: 0, Scale: 2);
///
/// public sealed partial class Product : Aggregate<ProductId>
/// {
///     public UnitPrice Price { get; private set; }
///     public bool Active { get; private set; } = true;
///
///     public static Task<Product> Create(CreateRequest r) => Create<Product>(r);
///
///     public void Raise(decimal percent) => Price = UnitPrice.Create(decimal.Round(Price.Value * (1 + (percent / 100)), 2));
/// }
///
/// public sealed partial class Visit : Aggregate<VisitId>
/// {
///     public Moment CreatedAt { get; }
///
///     public static Task<Visit> Create() => Create<Visit>(() => new Visit());
///
///     public static void Configure(EntityTypeBuilder<Visit> b) =>
///         b.Prune((v, keep) => v.CreatedAt < Moment.At(Clock.Now - keep), keep: 30.Days).Daily.At(3, 0);
/// }
///     ]]></code>
///     <para>From a job or a handler:</para>
///     <code><![CDATA[
/// await Product.Where(p => p.Active).ForEach(p => p.Raise(3));
///
/// await Product.Where(p => p.Price.Value == 0).ExecuteUpdate(s => s.SetProperty(p => p.Active, false));
///     ]]></code>
///     <para>On the rows picked:</para>
///     <code><![CDATA[
/// var picked = await Product.Where(p => p.Active).Select(p => p.Id);
///
/// try
/// {
///     await Product.Raise(picked, 3);
/// }
/// catch (RowsRefused<ProductId> refused)
/// {
///     foreach (var row in refused.Rows)
///     {
///         Console.WriteLine($"{row.Row}: {row.Refusal.Sentence}");
///     }
/// }
///     ]]></code>
/// </example>
/// <page address="data-writes" title="Many rows at once" group="Data" order="11" steps="none" search="Bulk update, import and upsert in EF Core, with rules" />
public static class BulkWrites
{
    extension<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(T)
        where T : class, IAggregate
    {
#pragma warning disable CA1000 // the aggregate's own static is the DX
        /// <summary>
        ///     The one aggregate <paramref name="match" /> finds, as it is stored — or, when none does, a new one
        ///     <paramref name="create" /> builds, saved through its rules:
        ///     <c>var (card, created) = await Card.FindOrCreate(c =&gt; c.Number == number, () =&gt; Card.FromFile(number))</c>.
        ///     A change to it is the aggregate's own operation, then <c>Save()</c>.
        /// </summary>
        /// <param name="match">
        ///     What makes one unique — back it with a unique index: when two callers create at once, the index refuses the
        ///     second insert and that caller is handed the row that won. An archived row matches as any other.
        /// </param>
        /// <param name="create">Builds the new one, through the aggregate's factory; not called when one matches.</param>
        /// <param name="cancellationToken">Cancels it; unset, the work this call belongs to does.</param>
        /// <returns>The aggregate found, loaded whole, or the one made, as saved — and whether it was made (a race lost to the unique index is not).</returns>
        /// <exception cref="InvalidOperationException"><paramref name="match" /> matched more than one.</exception>
        /// <exception cref="UnprocessableContent">
        ///     The new one's rules refused it, or a unique index the match does not pin down did (inside a <c>Db.Transaction</c>,
        ///     the one behind the match too).
        /// </exception>
        public static Task<(T Row, bool Created)> FindOrCreate(Expression<Func<T, bool>> match, Func<T> create, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(create);
            return BulkFindOrCreate.Run(match, () => Task.FromResult(create()), cancellationToken);
        }

        /// <summary>
        ///     The one aggregate <paramref name="match" /> finds, or a new one saved, as the synchronous overload does —
        ///     through an asynchronous factory.
        /// </summary>
        /// <param name="match">What makes one unique — back it with a unique index.</param>
        /// <param name="create">Builds the new one; not called when one matches.</param>
        /// <param name="cancellationToken">Cancels it; unset, the work this call belongs to does.</param>
        /// <returns>The aggregate found, loaded whole, or the one made, as saved — and whether it was made (a race lost to the unique index is not).</returns>
        /// <exception cref="InvalidOperationException"><paramref name="match" /> matched more than one.</exception>
        /// <exception cref="UnprocessableContent">The new one's rules refused it, or a unique index the match does not pin down did.</exception>
        public static Task<(T Row, bool Created)> FindOrCreate(
            Expression<Func<T, bool>> match, Func<Task<T>> create, CancellationToken cancellationToken = default) =>
            BulkFindOrCreate.Run(match, create, cancellationToken);

        /// <summary>
        ///     Imports <paramref name="rows" />: each made by <paramref name="make" /> — the aggregate's factory — and saved
        ///     through its rules, a batch to a transaction, with a fresh change tracker for each:
        ///     <c>var result = await Transaction.Import(lines, line =&gt; Loaded(file, line), o =&gt; o.OnInvalid = ImportFailure.Collect)</c>.
        /// </summary>
        /// <typeparam name="TRow">The rows: a file's lines, an API's records.</typeparam>
        /// <param name="rows">The rows, read once, a batch at a time.</param>
        /// <param name="make">Builds the aggregate of one row; a <see cref="UnprocessableContent" /> from it refuses the row.</param>
        /// <param name="configure">
        ///     <see cref="ImportOptions.BatchSize" /> and <see cref="ImportOptions.OnInvalid" />.
        /// </param>
        /// <param name="cancellationToken">Cancels the rest; unset, the work this call belongs to does.</param>
        /// <returns>How many were inserted, and the rows set aside with why.</returns>
        /// <exception cref="UnprocessableContent">A row was refused, and <see cref="ImportOptions.OnInvalid" /> is <see cref="ImportFailure.Stop" />.</exception>
        /// <exception cref="InvalidOperationException"><see cref="ImportFailure.Collect" /> asked inside a <c>Db.Transaction</c>.</exception>
        public static Task<ImportResult<TRow>> Import<TRow>(
            IEnumerable<TRow> rows, Func<TRow, T> make, Action<ImportOptions>? configure = null,
            CancellationToken cancellationToken = default) =>
            BulkImport.Run(rows, make, configure, cancellationToken);
#pragma warning restore CA1000
    }
}
