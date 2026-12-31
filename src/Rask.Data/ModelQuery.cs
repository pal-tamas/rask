using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     A read starts at the aggregate and is LINQ: <c>Product.Where(p => p.Stock > 0)</c>. Await it and the rows are there, read by
///     the database, with no context to open or pass on.
/// </summary>
/// <remarks>
///     <para>
///         The rows are of <c>ProductRead</c>, which the build makes from <c>Product</c>: the same members, no methods and nothing to
///         save. To change one, call the aggregate: <c>Product.Rename(row.Id, name)</c>.
///     </para>
///     <para><b>One row, or a number</b></para>
///     <list type="table">
///         <listheader><term>Write</term><description>You get</description></listheader>
///         <item><term><c>Product.Single(id)</c></term><description>the row, or the not-found page</description></item>
///         <item><term><c>Product.SingleOrDefault(id)</c></term><description>the row or <see langword="null" /></description></item>
///         <item><term><c>Product.Count(p => …)</c>, <c>Any</c></term><description>how many, whether there is one</description></item>
///         <item><term><c>Sum</c>, <c>Average</c>, <c>Min</c>, <c>Max</c></term><description>one column's figure; <c>p.Price.Value</c> is a value object's number</description></item>
///         <item><term><c>.Select(p => new { … })</c></term><description>only those columns</description></item>
///         <item><term><c>.ToDictionary(p => p.Id, p => p.Name)</c></term><description>a lookup of two columns</description></item>
///     </list>
///     <para><b>Other tables</b></para>
///     <para>
///         A reference is a property of the row, and so is the other end of it: <c>OrderRead.Product</c> and <c>ProductRead.Orders</c>.
///         Inside a query both are joins, written by themselves. The other end has the name of the row that holds the reference, in
///         the plural: <c>Order.Warehouse</c> gives <c>WarehouseRead.Orders</c>, and <c>Order.FromWarehouse</c> gives <c>OrdersFrom</c>.
///     </para>
///     <para><b>A list with filters</b></para>
///     <list type="table">
///         <listheader><term>Step</term><description>What it does</description></listheader>
///         <item><term><c>.Where(value, (o, v) => …)</c></term><description>every row when there is no value: null, a blank text, an empty list; a text is trimmed first</description></item>
///         <item><term><c>.Where(to, (o, to) => o.Placed.Day &lt;= to)</c></term><description>up to a day, all of it, on the app's clock</description></item>
///         <item><term><c>.Where(ids, (o, ids) => ids.Contains(o.ProductId))</c></term><description>one of these</description></item>
///         <item><term><c>.Select(Row).OrderBy(Sort, Dir)</c></term><description>the column of the row the address names; <c>ThenBy</c> decides between equal ones</description></item>
///         <item><term><c>.OrderBy(p => p.Name, direction)</c></term><description>the way the page's <c>SortDirection</c> says</description></item>
///         <item><term><c>.Paginate(page, 20)</c></term><description>one page of <c>Rows</c> with the <c>Total</c>; past the last it is the last</description></item>
///         <item><term><c>.Archived()</c>, <c>.WithArchived()</c></term><description>only the archived rows, or those as well; without either they are left out</description></item>
///     </list>
///     <para>
///         A query is a value: keep one in a static property, <c>Product.InStock</c>, and go on from it. A getter of the aggregate
///         may stand in a query, as <c>IsLow</c> does: the database runs its body. <c>Search(typed)</c> is
///         <see href="https://rask.sh/docs/guides/full-text-search/">full-text search</see>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Reading <c>order.Product</c> on a row that did not ask for it and finding <see langword="null" />. Nothing is loaded behind
///         a property: say <c>.Include(o => o.Product)</c>, or <c>Select</c> what you show.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
/// public sealed partial record UnitPrice(decimal Value) : Number(Value, Min: 0, Scale: 2);
///
/// public sealed partial class Product : Aggregate<ProductId>
/// {
///     public ProductName Name { get; private set; }
///     public UnitPrice Price { get; private set; }
///     public int Stock { get; private set; }
///
///     public bool IsLow => Stock < 5;
///
///     public static ModelQuery<ProductRead> InStock => Product.Where(p => p.Stock > 0);
///
///     public static Task<Product> Create(CreateRequest r) => Create<Product>(r);
/// }
///
/// public sealed partial class Order : Aggregate<OrderId>
/// {
///     public BelongsTo<Product> Product { get; private set; }
///     public int Quantity { get; private set; }
///
///     public static Task<Order> Create(CreateRequest r) => Create<Order>(r);
/// }
///     ]]></code>
///     <para>Anywhere in the app:</para>
///     <code><![CDATA[
/// var low = await Product.Where(p => p.IsLow).OrderBy(p => p.Name);
/// var worth = await Product.InStock.Sum(p => p.Price.Value * p.Stock);
///
/// var ropes = await Order.Where(o => o.Product.Name.StartsWith("Rope")).Include(o => o.Product);
/// var unsold = await Product.Where(p => !p.Orders.Any()).Select(p => p.Name);
///     ]]></code>
///     <para>A page keeps its filter in the address, and reads again by itself when a product is saved:</para>
///     <code><![CDATA[
/// [Route("/products")]
/// public sealed partial class ProductList : Component
/// {
///     [QueryParam] public string? Name { get; set; }
///     [QueryParam] public int? Page { get; set; }
///
///     private Query<RowPage<ProductRead>> Listed => Query(() => Product.All
///         .Where(Name, (p, name) => p.Name.Contains(name))
///         .OrderBy(p => p.Name)
///         .Paginate(Page ?? 1, 20));
///
///     protected override Component? Render() =>
///         Ul[(Listed.Data?.Rows ?? []).Select(p => Li.Key(p.Id)[p.Name, " ", Format.Money(p.Price.Value)])];
/// }
///     ]]></code>
/// </example>
/// <page address="data" title="Reading data" group="Data" order="5" steps="none" search="EF Core queries from the aggregate, with no DbContext" description="Read rows with LINQ from the aggregate itself: one row, a figure, a joined table, a page of a filtered and sorted list. The database does the work." />
/// <typeparam name="TEntity">The rows it reads: a generated read face, <c>ProductRead</c>.</typeparam>
// Not sealed for ModelQuery<TEntity, TIncluded> alone, the query an Include returns: no constructor is reachable outside Rask.Data.
public partial class ModelQuery<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity> : IAskedQuery, Core.IRead<List<TEntity>>
    where TEntity : class
{
    private readonly Func<IQueryable<TEntity>, IQueryable<TEntity>>? _compose;
    private readonly bool _ordered;

    // A Search whose text held no word filters and ranks nothing, but the caller wrote it as an ordering, so a ThenBy
    // after it has to keep working — as the ordering itself — rather than fail exactly while the search box is empty.
    private readonly bool _unrankedSearch;

    // ForUpdate(): the rows are read under the update lock, which only a Db.Transaction holds past the read.
    private readonly bool _forUpdate;

    // Archived() / WithArchived(): an archivable aggregate's archived rows are left out unless the read asks for them.
    private readonly ArchivedRows _archived;

    /// <summary>
    ///     Whether a filter of it may be left out, <c>Where(value, …)</c>: a value that happens to be missing makes it every row, so no set write
    ///     runs over it.
    /// </summary>
    internal bool LeavesOut { get; private protected init; }

    /// <summary>Which of an archivable aggregate's rows the query reads.</summary>
    internal ArchivedRows ArchivedMode => _archived;

    internal ModelQuery()
    {
    }

    private protected ModelQuery(
        Func<IQueryable<TEntity>, IQueryable<TEntity>>? compose, bool ordered, bool unrankedSearch, bool forUpdate, ArchivedRows archived)
    {
        _compose = compose;
        _ordered = ordered;
        _unrankedSearch = unrankedSearch;
        _forUpdate = forUpdate;
        _archived = archived;
    }

    /// <summary>Filters the query. Composes with any filter already applied.</summary>
    public ModelQuery<TEntity> Where(Expression<Func<TEntity, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Then(q => q.Where(predicate), _ordered, _unrankedSearch);
    }

    /// <summary>
    ///     Narrows the query to the rows whose indexed text contains every word of <paramref name="text" />, best
    ///     match first. The entity must declare <c>HasFullTextSearch</c>.
    /// </summary>
    /// <remarks>
    ///     Text with no word in it filters nothing, so an empty search box lists everything. A later
    ///     <see cref="OrderBy{TKey}(Expression{Func{TEntity, TKey}})" /> replaces best-match order. See
    ///     <see cref="FullTextQueryableExtensions.Search{TEntity}" />.
    /// </remarks>
    public ModelQuery<TEntity> Search(string? text)
    {
        if (FullTextQuery.Compile(text) is not null)
        {
            return Then(q => q.Search(text), ordered: true);
        }

        return _ordered ? this : new ModelQuery<TEntity>(_compose, _ordered, unrankedSearch: true, _forUpdate, _archived) { LeavesOut = LeavesOut };
    }

    /// <summary>Orders the query ascending, replacing any ordering already applied.</summary>
    public ModelQuery<TEntity> OrderBy<TKey>(Expression<Func<TEntity, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        return Then(q => q.OrderBy(keySelector), ordered: true);
    }

    /// <summary>Orders the query descending, replacing any ordering already applied.</summary>
    public ModelQuery<TEntity> OrderByDescending<TKey>(Expression<Func<TEntity, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        return Then(q => q.OrderByDescending(keySelector), ordered: true);
    }

    /// <summary>Adds a secondary ascending ordering.</summary>
    /// <exception cref="InvalidOperationException">Nothing has been ordered yet.</exception>
    public ModelQuery<TEntity> ThenBy<TKey>(Expression<Func<TEntity, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        if (_unrankedSearch)
        {
            return OrderBy(keySelector);
        }

        RequireOrdering(nameof(ThenBy));
        return Then(q => RowPaging.Continued(q, keySelector, descending: false) ?? throw Cut(nameof(ThenBy)), ordered: true);
    }

    /// <summary>Adds a secondary descending ordering.</summary>
    /// <exception cref="InvalidOperationException">Nothing has been ordered yet.</exception>
    public ModelQuery<TEntity> ThenByDescending<TKey>(Expression<Func<TEntity, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        if (_unrankedSearch)
        {
            return OrderByDescending(keySelector);
        }

        RequireOrdering(nameof(ThenByDescending));
        return Then(q => RowPaging.Continued(q, keySelector, descending: true) ?? throw Cut(nameof(ThenByDescending)), ordered: true);
    }

    /// <summary>Skips <paramref name="count" /> rows.</summary>
    public ModelQuery<TEntity> Skip(int count) => Then(q => q.Skip(count), _ordered, _unrankedSearch);

    /// <summary>Takes at most <paramref name="count" /> rows.</summary>
    public ModelQuery<TEntity> Take(int count) => Then(q => q.Take(count), _ordered, _unrankedSearch);

    /// <summary>Eager-loads a related navigation; <c>ThenInclude</c> right after it loads one of that navigation's own.</summary>
    /// <typeparam name="TProperty">The navigation's type: a read face, or a list of them.</typeparam>
    /// <param name="navigation">The navigation — <c>f =&gt; f.Vehicle</c>.</param>
    /// <returns>The query, which <c>ThenInclude</c> continues.</returns>
    public ModelQuery<TEntity, TProperty> Include<TProperty>(Expression<Func<TEntity, TProperty>> navigation)
    {
        ArgumentNullException.ThrowIfNull(navigation);
        return Including<TProperty>(q => q.Include(navigation));
    }

    /// <summary>Eager-loads a related navigation named by a path, as EF Core's string overload does.</summary>
    public ModelQuery<TEntity> Include(string navigationPropertyPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(navigationPropertyPath);
        return Then(q => q.Include(navigationPropertyPath), _ordered, _unrankedSearch);
    }

    /// <summary>
    ///     The archived rows alone — what a list's "Archived" filter shows: <c>await Folder.Where(…).Archived()</c>.
    /// </summary>
    /// <remarks>On a read face whose aggregate declares no <c>ArchivedAt</c> there is nothing archived: every row.</remarks>
    public ModelQuery<TEntity> Archived() => new(_compose, _ordered, _unrankedSearch, _forUpdate, ArchivedRows.Only) { LeavesOut = LeavesOut };

    /// <summary>
    ///     The archived rows alone when <paramref name="only" /> is true — a list's "Archived" filter, switched on — and
    ///     the rows in use otherwise: <c>Folder.Where(…).Archived(Archived).Paginate(Page, 50)</c>.
    /// </summary>
    /// <param name="only">Whether the list shows the archived rows rather than the ones in use.</param>
    public ModelQuery<TEntity> Archived(bool only) =>
        new(_compose, _ordered, _unrankedSearch, _forUpdate, only ? ArchivedRows.Only : ArchivedRows.Hidden) { LeavesOut = LeavesOut };

    /// <summary>
    ///     The rows in use and the archived ones together. Every read of an aggregate that declares <c>Moment? ArchivedAt</c> leaves its
    ///     archived rows out unless it says this or <see cref="Archived()" />.
    /// </summary>
    public ModelQuery<TEntity> WithArchived() => new(_compose, _ordered, _unrankedSearch, _forUpdate, ArchivedRows.Shown) { LeavesOut = LeavesOut };

    /// <summary>
    ///     Reads every tenant's rows, for the one query this says it of:
    ///     <c>await Parcel.Across("a note lent to a partner").Any(…)</c>.
    /// </summary>
    /// <param name="reason">
    ///     Why this read crosses the tenant boundary, in a few words — required, so every crossing says what it is for
    ///     where a reviewer reads it.
    /// </param>
    /// <returns>The same query, with the tenant filter lifted from every table it reads.</returns>
    /// <remarks>
    ///     <para>
    ///         The per-query form of <c>Tenant.Across()</c>: the tenant filter is a named filter, and this lifts
    ///         that one alone.
    ///         A child read through its parent is read across as well, since its filter is the same one.
    ///     </para>
    ///     <para>
    ///         It only reads. A row it hands back that is then changed is saved in the tenant it belongs to, and a save
    ///         into another is refused as any is; a rule that must SEE every tenant's rows — a user name unique
    ///         across all of them — asks with this inside its <c>Saving()</c>.
    ///     </para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="reason" /> is empty.</exception>
    public ModelQuery<TEntity> Across(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return Then(q => q.IgnoreQueryFilters([ModelBuilderExtensions.TenantFilter]), _ordered, _unrankedSearch);
    }

    /// <summary>
    ///     The same query with every query filter lifted — the tenant's and the app's own — and the archived rows in: a test's
    ///     <c>X.IgnoreQueryFilters()</c> (Rask.Testing.Data), never an app's read.
    /// </summary>
    internal ModelQuery<TEntity> Unfiltered() => Then(q => q.IgnoreQueryFilters(), _ordered, _unrankedSearch).WithArchived();

    /// <summary>Splits the query's joins into separate round trips.</summary>
    public ModelQuery<TEntity> AsSplitQuery() => Then(q => q.AsSplitQuery(), _ordered, _unrankedSearch);

    /// <summary>
    ///     Reads the rows under an update lock, held to the end of the <c>Db.Transaction</c> the read runs in:
    ///     <c>await Product.Where(p =&gt; p.Id == id).ForUpdate()</c>. Another writer of the same rows waits for the
    ///     commit instead of reading what this one is about to change.
    /// </summary>
    /// <returns>The same query, read under the lock.</returns>
    /// <remarks>
    ///     <para>
    ///         Written in each database's own words: <c>WITH (UPDLOCK, HOLDLOCK)</c> on the query's first table on SQL
    ///         Server, <c>FOR UPDATE OF</c> it on PostgreSQL, and as it is on SQLite, whose one writer serializes the
    ///         transaction already. The rows of a joined table (an <c>Include</c>) are not locked: lock them by their
    ///         own query.
    ///     </para>
    ///     <para>
    ///         It locks the rows a read hands back, so a count or an <c>Any</c> of a locked query is refused — PostgreSQL
    ///         locks no rows of an aggregate. Read the rows, and count them in memory.
    ///     </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The query runs outside a <c>Db.Transaction</c>.</exception>
    public ModelQuery<TEntity> ForUpdate() =>
        new(_compose, _ordered, _unrankedSearch, forUpdate: true, _archived) { LeavesOut = LeavesOut };

    /// <summary>Projects each row, giving a query that returns <typeparamref name="TResult" />.</summary>
    /// <remarks>
    ///     The point of projecting in the database rather than after awaiting the query is that the
    ///     unread columns are never fetched. The result is no longer an entity, so it has the read operators
    ///     and nothing else.
    /// </remarks>
    public Projection<TEntity, TResult> Select<TResult>(Expression<Func<TEntity, TResult>> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        return new Projection<TEntity, TResult>(
            context => context is null ? QuestionRows<TEntity>.Table.CreateQuery<TEntity>(((IAskedQuery)this).Asked) : Apply(context),
            selector, _forUpdate ? Subject : null, _ordered || _unrankedSearch);
    }

    /// <summary>
    ///     This query as a standard <see cref="IQueryable{T}" /> that holds no context, for a component that
    ///     composes its own LINQ — <c>Product.Where(p =&gt; p.Active).AsQueryable().Skip(20).Take(20)</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Every execution — a synchronous <c>Count()</c> or <c>ToList()</c>, an awaited
    ///         EF Core <c>ToListAsync()</c> or <c>CountAsync()</c> — opens a context for itself and disposes it
    ///         afterwards, so the queryable is safe to hold in a field for as long as a page lives.
    ///         Rows are untracked, as they are everywhere else.
    ///     </para>
    ///     <para>
    ///         The operators composed on this query so far travel with it, EF Core's own included. EF Core's
    ///         extension methods called on the queryable this returns do nothing, because EF only applies
    ///         them to its own provider — put <c>Include</c> or <c>AsSplitQuery</c> here first.
    ///     </para>
    ///     <para>
    ///         Where a row has no navigation to another, a second read face may stand inside the LINQ as a lookup:
    ///         <c>Category.AsQueryable().Where(c =&gt; c.Id == p.CategoryId)</c> in an <c>OrderBy</c> is a subquery of the
    ///         same statement, read through the tenant filter as the outer rows are.
    ///     </para>
    /// </remarks>
    public IQueryable<TEntity> AsQueryable() => new ModelQueryProvider<TEntity>(this).Root;

    /// <summary>Runs the query and hands back every row: <c>await Product.Where(p =&gt; p.InStock)</c>.</summary>
    /// <remarks>Cancelled by <see cref="Current.Cancellation" />, the work this read belongs to.</remarks>
    public System.Runtime.CompilerServices.TaskAwaiter<List<TEntity>> GetAwaiter() =>
        RunAsync(static (q, ct) => q.ToListAsync(ct), default).GetAwaiter();

    /// <summary>Every row, for a component's <c>Query(() =&gt; Product.Where(…))</c>.</summary>
    Task<List<TEntity>> Core.IRead<List<TEntity>>.Run(CancellationToken cancellationToken) =>
        RunAsync(static (q, ct) => q.ToListAsync(ct), cancellationToken);

    /// <summary>Runs the query as <see cref="GetAwaiter" /> does, resuming on the captured context or not.</summary>
    /// <param name="continueOnCapturedContext">Whether to resume on the context the await started on.</param>
    public System.Runtime.CompilerServices.ConfiguredTaskAwaitable<List<TEntity>> ConfigureAwait(bool continueOnCapturedContext) =>
        RunAsync(static (q, ct) => q.ToListAsync(ct), default).ConfigureAwait(continueOnCapturedContext);

    /// <summary>The first row, as LINQ's <c>First</c>: <c>await Product.Where(p =&gt; p.Id == id).First()</c>.</summary>
    /// <exception cref="NotFound">
    ///     The query matched nothing — call <see cref="FirstOrDefault(CancellationToken)" /> when that is expected.
    /// </exception>
    public Task<TEntity> First(CancellationToken cancellationToken = default) =>
        RunAsync(static (q, ct) => QueryTerminals.First(q, typeof(TEntity), ct), cancellationToken);

    /// <summary>The first row matching <paramref name="predicate" />, as LINQ's <c>First</c>.</summary>
    /// <exception cref="NotFound">
    ///     No row matched — call <see cref="FirstOrDefault(Expression{Func{TEntity, bool}}, CancellationToken)" /> when
    ///     that is expected.
    /// </exception>
    public Task<TEntity> First(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Where(predicate).First(cancellationToken);
    }

    /// <summary>The first row, or <c>null</c> when the query matched nothing.</summary>
    public Task<TEntity?> FirstOrDefault(CancellationToken cancellationToken = default) =>
        RunAsync(static (q, ct) => q.FirstOrDefaultAsync(ct), cancellationToken);

    /// <summary>The first row matching <paramref name="predicate" />, or <c>null</c> when none does.</summary>
    public Task<TEntity?> FirstOrDefault(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Where(predicate).FirstOrDefault(cancellationToken);
    }

#pragma warning disable CA1720 // Single is LINQ's word for "the only row", which a .NET reader already knows
    /// <summary>The only row, as LINQ's <c>Single</c>.</summary>
    /// <exception cref="NotFound">
    ///     The query matched nothing — call <see cref="SingleOrDefault(CancellationToken)" /> when that is expected.
    /// </exception>
    /// <exception cref="InvalidOperationException">The query matched more than one row.</exception>
    public Task<TEntity> Single(CancellationToken cancellationToken = default) =>
        RunAsync(static (q, ct) => QueryTerminals.Single(q, typeof(TEntity), ct), cancellationToken);

    /// <summary>The only row matching <paramref name="predicate" />, as LINQ's <c>Single</c>.</summary>
    /// <exception cref="NotFound">No row matched.</exception>
    /// <exception cref="InvalidOperationException">More than one row matched.</exception>
    public Task<TEntity> Single(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Where(predicate).Single(cancellationToken);
    }

    /// <summary>The only row, or <c>null</c> when the query matched nothing.</summary>
    /// <exception cref="InvalidOperationException">The query matched more than one row.</exception>
    public Task<TEntity?> SingleOrDefault(CancellationToken cancellationToken = default) =>
        RunAsync(static (q, ct) => QueryTerminals.SingleOrDefault(q, typeof(TEntity), ct), cancellationToken);

    /// <summary>The only row matching <paramref name="predicate" />, or <c>null</c> when none does.</summary>
    /// <exception cref="InvalidOperationException">More than one row matched.</exception>
    public Task<TEntity?> SingleOrDefault(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Where(predicate).SingleOrDefault(cancellationToken);
    }
#pragma warning restore CA1720

    /// <summary>How many rows match.</summary>
    public Task<int> Count(CancellationToken cancellationToken = default)
    {
        RefuseAggregate(nameof(Count));
        return RunAsync(static (q, ct) => q.CountAsync(ct), cancellationToken);
    }

    /// <summary>How many rows match <paramref name="predicate" />.</summary>
    public Task<int> Count(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Where(predicate).Count(cancellationToken);
    }

    /// <summary>How many rows match, as a <see cref="long" />.</summary>
    public Task<long> LongCount(CancellationToken cancellationToken = default)
    {
        RefuseAggregate(nameof(LongCount));
        return RunAsync(static (q, ct) => q.LongCountAsync(ct), cancellationToken);
    }

    /// <summary>Whether the query matches any row.</summary>
    public Task<bool> Any(CancellationToken cancellationToken = default)
    {
        RefuseAggregate(nameof(Any));
        return RunAsync(static (q, ct) => q.AnyAsync(ct), cancellationToken);
    }

    /// <summary>Whether any row matches <paramref name="predicate" />.</summary>
    public Task<bool> Any(
        Expression<Func<TEntity, bool>> predicate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Where(predicate).Any(cancellationToken);
    }

    /// <summary>Enumerates the query, streaming rows as the database produces them.</summary>
    /// <remarks>
    ///     The context stays open for the lifetime of the enumeration, so consume it promptly — this is for
    ///     a large read that should not be materialised whole, not for holding a cursor across renders.
    /// </remarks>
    public async IAsyncEnumerable<TEntity> AsAsyncEnumerable(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var context = ReadDb.OpenFor<TEntity>();
        await using var contextScope = context.ConfigureAwait(false);

        await foreach (var entity in Open(context)
                           .AsAsyncEnumerable()
                           .WithCancellation(Ambient.Or(cancellationToken))
                           .ConfigureAwait(false))
        {
            yield return entity;
        }
    }

    /// <summary>
    ///     The rows as a picker's choices: a page at a time for what was typed — searched case and accents aside, in the
    ///     app's text order, then by <paramref name="id" /> — and one row by its id, through the tenant in flight.
    /// </summary>
    /// <typeparam name="TKey">The id's type.</typeparam>
    /// <param name="id">The id each row stands for: <c>c =&gt; c.Id</c>.</param>
    /// <param name="text">The words a row shows and is found by: <c>c =&gt; c.Name</c>. Runs in the database.</param>
    /// <param name="detail">The muted line under the words, found by too; null for none. Runs in the database.</param>
    /// <returns>The source, which reads nothing until it is asked.</returns>
    /// <remarks>
    ///     <code>
    /// var page = await Company.Where(c =&gt; c.Active).Choices(c =&gt; c.Id, c =&gt; c.Name).Page(typed, 0, 50, picked: [held]);
    ///     </code>
    ///     The read face's own <c>Company.Choices(c =&gt; c.Name)</c>, <c>Company.Choice(id, c =&gt; c.Name)</c> and
    ///     <c>Company.ChoicePage(c =&gt; c.Name, typed, skip, take)</c> are this over every row.
    /// </remarks>
    public IChoiceSource<TKey> Choices<TKey>(
        Expression<Func<TEntity, TKey>> id, Expression<Func<TEntity, string>> text, Expression<Func<TEntity, string?>>? detail = null)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(text);
        return new ModelChoices<TEntity, TKey>(this, id, text, detail);
    }

    /// <summary>
    ///     The rows as a picker's choices whose words the app writes — an invoice with its day, a period by its name — found by what
    ///     <paramref name="search" /> says and in the query's own order:
    ///     <c>Invoice.OrderBy(i =&gt; i.Number).Choices(i =&gt; i.Id, i =&gt; Named(i), search: (i, words) =&gt; i.Number.Value.Contains(words))</c>.
    /// </summary>
    /// <typeparam name="TKey">The id's type.</typeparam>
    /// <param name="id">The id each row stands for: <c>i =&gt; i.Id</c>.</param>
    /// <param name="text">The words a row shows, made in the app of the columns it reads.</param>
    /// <param name="search">Whether a row is found by what was typed, trimmed. Runs in the database; not asked while nothing is typed.</param>
    /// <param name="detail">The muted line under the words, made in the app too; null for none.</param>
    /// <returns>The source, which reads nothing until it is asked.</returns>
    /// <remarks>Rows equal in the query's order come in the order of their key, and a query with no order in that alone.</remarks>
    public IChoiceSource<TKey> Choices<TKey>(
        Expression<Func<TEntity, TKey>> id,
        Expression<Func<TEntity, string>> text,
        Expression<Func<TEntity, string, bool>> search,
        Expression<Func<TEntity, string?>>? detail = null)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(search);
        return new ModelChoices<TEntity, TKey>(this, id, text, detail, search);
    }

    /// <summary>
    ///     The rows as a picker's choices, shown as the text a value object holds — <c>c =&gt; c.Name</c>, a
    ///     <c>DriverName</c> — read straight from its column.
    /// </summary>
    /// <typeparam name="TKey">The id's type.</typeparam>
    /// <param name="id">The id each row stands for: <c>c =&gt; c.Id</c>.</param>
    /// <param name="text">The value object of text a row shows and is found by: <c>c =&gt; c.Name</c>.</param>
    /// <param name="detail">The value object of text under the words, found by too; null for none.</param>
    /// <returns>The source, which reads nothing until it is asked.</returns>
    /// <remarks>A plain string beside a value object is read by its own <c>.Value</c>: <c>c =&gt; c.Name.Value</c>.</remarks>
    public IChoiceSource<TKey> Choices<TKey>(
        Expression<Func<TEntity, TKey>> id, Expression<Func<TEntity, Text>> text, Expression<Func<TEntity, Text?>>? detail = null)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(text);
        return new ModelChoices<TEntity, TKey>(this, id, ChoiceTexts.Held(text), ChoiceTexts.HeldOrNone(detail));
    }

    /// <summary>
    ///     Runs <paramref name="read" /> over the query on one context of its own, which it is handed too — for reads that
    ///     ask what its model knows.
    /// </summary>
    internal async Task<TResult> Read<TResult>(
        Func<DbContext, IQueryable<TEntity>, CancellationToken, Task<TResult>> read, CancellationToken cancellationToken)
    {
        using var loading = RowLoading.Read();
        var context = ReadDb.OpenFor<TEntity>();
        await using var contextScope = context.ConfigureAwait(false);
        return await read(context, Open(context), Ambient.Or(cancellationToken)).ConfigureAwait(false);
    }

    // Untracked is decided at the head of the query rather than composed, so every read — through this
    // type, a projection, or AsQueryable — starts from the same no-tracking source.
    // A locked read is tagged first, so its SQL starts with the tag ForUpdateSql rewrites by.
    internal IQueryable<TEntity> Apply(DbContext context)
    {
        var head = ArchivedRowsFilter.Apply(context.Set<TEntity>().AsNoTracking(), context, _archived);
        if (_forUpdate)
        {
            GeneratedLocks.DemandTransaction($"{Subject}.Where(…).ForUpdate()");
            head = head.TagWith(ForUpdateSql.Tag);
        }

        return _compose is null ? head : _compose(head);
    }

    /// <inheritdoc />
    // The operators composed so far, over the stand-in for the table: what a picker's source says it asks.
    Expression IAskedQuery.Asked => (_compose is null ? QuestionRows<TEntity>.Table : _compose(QuestionRows<TEntity>.Table)).Expression;

    // What the read face is called where the app writes it: Product, for the ProductRead the query reads.
    private static string Subject =>
        typeof(TEntity).Name is var name && name.EndsWith("Read", StringComparison.Ordinal) && name.Length > 4
            ? name[..^4]
            : typeof(TEntity).Name;

    // A lock is held on the rows a read hands back, and PostgreSQL holds none for an aggregate: refused on every database.
    private void RefuseAggregate(string terminal)
    {
        if (_forUpdate)
        {
            throw ForUpdateSql.Aggregate(Subject, terminal);
        }
    }

    // The query over the context's own set, with every model query its lambdas use — another read face's
    // AsQueryable() in a Where or an OrderBy — bound to that same context, so the whole read is one statement.
    private IQueryable<TEntity> Open(DbContext context) =>
        ModelQueryBinder.BindNested(Apply(context), context);

    // The query after an Include or a ThenInclude: the same, plus the navigation a ThenInclude continues from.
    private protected ModelQuery<TEntity, TIncluded> Including<TIncluded>(Func<IQueryable<TEntity>, IQueryable<TEntity>> step)
    {
        var previous = _compose;
        return new ModelQuery<TEntity, TIncluded>(previous is null ? step : q => step(previous(q)), _ordered, _unrankedSearch, _forUpdate, _archived)
        {
            LeavesOut = LeavesOut,
        };
    }

    private ModelQuery<TEntity> Then(
        Func<IQueryable<TEntity>, IQueryable<TEntity>> step,
        bool ordered,
        bool unrankedSearch = false)
    {
        var previous = _compose;
        return new ModelQuery<TEntity>(previous is null ? step : q => step(previous(q)), ordered, unrankedSearch, _forUpdate, _archived)
        {
            LeavesOut = LeavesOut,
        };
    }

    private static InvalidOperationException Cut(string member) =>
        new($"{member} adds to the order of a query whose Skip or Take came after it — order it first, then cut it.");

    private void RequireOrdering(string member)
    {
        if (!_ordered)
        {
            throw new InvalidOperationException(
                $"{member} needs an ordering to add to — call OrderBy or OrderByDescending first.");
        }
    }

    private async Task<TResult> RunAsync<TResult>(
        Func<IQueryable<TEntity>, CancellationToken, Task<TResult>> run,
        CancellationToken cancellationToken)
    {
        using var loading = RowLoading.Read();
        var context = ReadDb.OpenFor<TEntity>();
        await using var contextScope = context.ConfigureAwait(false);
        var result = await run(Open(context), Ambient.Or(cancellationToken)).ConfigureAwait(false);

        // What the aggregate gates, emptied on the rows a read face hands back while its gate is shut.
        if (GatedMembers.Any && typeof(IReadModel).IsAssignableFrom(typeof(TEntity)))
        {
            GatedReads.Hide<TEntity>(context, result);
        }

        return result;
    }
}
