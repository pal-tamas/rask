using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     An aggregate is a thing of your business with everything it holds: loaded, changed and saved as one. Each of its public
///     methods is a write the app can call.
/// </summary>
/// <remarks>
///     <para>You write no id type, no table, no service and no registration. The build makes, beside the class:</para>
///     <list type="table">
///         <listheader><term>Call</term><description>What it does</description></listheader>
///         <item><term><c>Product.Create(…)</c></term><description>makes one, saves it, hands it back with its id</description></item>
///         <item><term><c>Product.Reprice(id, version, …)</c></term><description>loads it, runs the method, saves it, in one transaction</description></item>
///         <item><term><c>Product.Reprice(product, …)</c></term><description>the same, for the version of the one you have read</description></item>
///         <item><term><c>Product.Reprice(id, …)</c></term><description>the same with no version said: from a page the one it shows, in a job the latest</description></item>
///         <item><term><c>Product.Where(…)</c>, <c>OrderBy</c>, <c>Count</c></term><description>reads rows, with no behaviour and nothing to save</description></item>
///         <item><term><c>Product.Find(id, version)</c></term><description>the aggregate itself, for several steps and one <c>Save()</c></description></item>
///         <item><term><c>Product.RepriceRequest</c></term><description>what a form over <c>Reprice</c> fills in</description></item>
///     </list>
///     <para><b>Where a rule goes</b></para>
///     <list type="table">
///         <listheader><term>The rule</term><description>Where it is written</description></listheader>
///         <item><term>one value: a length, a range</term><description>its value object: <c>Number(Value, Min: 0)</c></description></item>
///         <item><term>one step: a discontinued product keeps its price</term><description>the method: <c>Conflict.When(…)</c></description></item>
///         <item><term>every save: two values that must agree</term><description><c>protected override IAsyncEnumerable&lt;Problem&gt; Saving()</c></description></item>
///         <item><term>may it go</term><description><c>protected override IAsyncEnumerable&lt;Problem&gt; Deleting()</c></description></item>
///         <item><term>a name taken</term><description>its value object, <see href="https://rask.sh/docs/guides/tables/#what-needs-no-line">unique in the database</see></description></item>
///         <item><term>who may</term><description><c>[Authorize(Roles = "admin")]</c> on the class or on the method</description></item>
///     </list>
///     <para>A form asks every one of them as its fields are left, so no page repeats a rule.</para>
///     <para><b>What the class opens</b></para>
///     <para>
///         An aggregate cannot be deleted until it says so: <c>public new void Delete() => base.Delete();</c>. Declare
///         <c>public Moment CreatedAt { get; }</c> or <c>UpdatedAt</c> and Rask fills it in. Every aggregate has a
///         <see cref="Version" />: a save over a newer one is refused, and the reader is told.
///     </para>
///     <para><b>Another aggregate</b></para>
///     <para>
///         One write changes one aggregate. What follows elsewhere follows from an event: <see cref="Raise" /> it in the method, and
///         the other aggregate hears it after the save, in its own transaction.
///         <see href="https://rask.sh/docs/guides/outbox/">Events</see> has the rest.
///     </para>
///     <para>
///         A step also runs as a check, while a form is filled in and when somebody else saved first. So it changes its own aggregate and calls nothing
///         outside: no mail, no HTTP, no other aggregate's save.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         <c>product.Reprice(price)</c> on an aggregate you have found changes the one in your hand and stores nothing. Call
///         <c>await product.Save()</c> after the last step, or <c>Product.Reprice(product, price)</c>, which does all of it.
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
///     public bool Discontinued { get; private set; }
///
///     public static Task<Product> Create(ProductName name, UnitPrice price) =>
///         Create<Product>(() => new Product { Name = name, Price = price });
///
///     public void Reprice(UnitPrice price)
///     {
///         Conflict.When(Discontinued, "A discontinued product keeps its last price.");
///         Price = price;
///     }
///
///     public void Discontinue() => Discontinued = true;
/// }
///     ]]></code>
///     <para>Anywhere in the app:</para>
///     <code><![CDATA[
/// var product = await Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m));
/// await Product.Reprice(product, UnitPrice.Create(12.50m));
///
/// var cheap = await Product.Where(p => p.Price.Value < 10).OrderBy(p => p.Name);
///     ]]></code>
///     <para>And a form over one of its methods:</para>
///     <code><![CDATA[
/// [Route("/products/{Id}/price")]
/// public sealed partial class ProductPrice : Component
/// {
///     public ProductId Id { get; set; }
///
///     private Query<Product.RepriceRequest> Model => Query(() => Product.RepriceRequest.Of(Id));
///
///     protected override Component? Render() =>
///         Ui.Form.Model(Model).OnSubmit(r => Product.Reprice(Id, r))[r => [
///             Ui.Field.Bind(() => r.Price).Label("Price"),
///             Ui.Button.Submit["Save"]
///         ]];
/// }
///     ]]></code>
/// </example>
/// <typeparam name="TId">The key. A name nothing declares, <c>ProductId</c>, is made for you.</typeparam>
/// <page address="domain" title="Aggregates" group="Data" order="1" search="DDD aggregates in C# with EF Core, without services" />
public abstract class Aggregate<TId> : Entity<TId>, IAggregate, IHasDomainEvents, IStoredAggregate, IAttemptState, IProjectionCarrier
{
    // Made on the first Raise: a row that is only read never raises one, and a queue or a list page reads thousands.
    private List<IEvent>? _domainEvents;

    // False while only code has held it: see IStoredAggregate.
    private bool _stored;

    // Set by Delete(): the next Save() deletes it rather than writing it.
    private bool _deleteMarked;

    /// <summary>
    /// The optimistic-concurrency token: bumped on every save of the aggregate, and compared on the next one, so
    /// a save built from a stale copy is refused — "someone else changed this", a failure about the whole form.
    /// Every aggregate has it; a new one starts at 1, and so do the rows a migration gives the column.
    /// </summary>
#pragma warning disable S1144 // EF materializes and bumps the column through the setter
    public RowVersion Version { get; private set; } = RowVersion.First;
#pragma warning restore S1144

    /// <inheritdoc/>
    public IReadOnlyList<IEvent> DomainEvents => _domainEvents ?? (IReadOnlyList<IEvent>)[];

    /// <summary>Records a domain event to be published after the aggregate's change commits.</summary>
    protected void Raise(IEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        (_domainEvents ??= []).Add(domainEvent);
    }

    /// <summary>
    /// Marks this aggregate deleted: its next <c>Save()</c> deletes it — its <c>Deleting()</c> asked then — its row and
    /// its children.
    /// </summary>
    /// <remarks>
    /// An aggregate opts into deletion by making it public — <c>public new void Delete() =&gt; base.Delete();</c> — and only
    /// then gets <c>X.Delete(id)</c> and an editor's Delete, each of which calls that public <c>Delete()</c> first. A
    /// <c>Delete()</c> of its own may check or record something before it calls this one.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Its assembly is given read faces only, so it has no generated writes.</exception>
    protected void Delete()
    {
        ReadFacesOnlyWrites.Refuse(this, "Delete()");
        _deleteMarked = true;
    }

#pragma warning disable CA1000 // an opener calls Create<Product>(r) bare, which only a member of its own base offers, and Aggregate<TId> derives from the generic Entity<TId>: no non-generic base can hold it
    /// <summary>
    ///     Creates a <typeparamref name="TSelf" /> from <paramref name="draft" /> through the mapping the generator writes, and
    ///     saves it as one write: the draft's own rules (<c>IRules</c>) and the opener's roles asked, then in one
    ///     <c>Db.Transaction</c> the draft mapped, its rules asked and the aggregate saved — its <c>Creating()</c> and
    ///     <c>Saving()</c> asked — and handed back.
    /// </summary>
    /// <remarks>
    ///     An aggregate opens its create with a public one-liner, which is then its entry: <c>public static Task&lt;Product&gt;
    ///     Create(CreateRequest r) =&gt; Create&lt;Product&gt;(r);</c>. Each draft member writes the stored member of its name.
    /// </remarks>
    /// <typeparam name="TSelf">The aggregate created.</typeparam>
    /// <param name="draft">The draft: the generated <c>CreateRequest</c>, or a type of the app's own.</param>
    /// <param name="operation">The opener's name, for its roles; filled in by the compiler.</param>
    /// <returns>The saved aggregate, once committed.</returns>
    protected static Task<TSelf> Create<[DynamicallyAccessedMembers(DataTrimming.Entity)] TSelf>(
        object draft, [CallerMemberName] string operation = "")
        where TSelf : Aggregate<TId> =>
        GeneratedDrafts.Open<TSelf>(operation, cancellationToken => GeneratedDrafts.Map<TSelf>(draft, cancellationToken), before: null, draft);

    /// <summary>
    ///     Creates a <typeparamref name="TSelf" /> from <paramref name="draft" />, runs <paramref name="before" /> on it, and
    ///     saves it as one write, as <see cref="Create{TSelf}(object, string)" /> does.
    /// </summary>
    /// <typeparam name="TSelf">The aggregate created.</typeparam>
    /// <param name="draft">The draft: the generated <c>CreateRequest</c>, or a type of the app's own.</param>
    /// <param name="before">What the opener does to the new aggregate before it is saved: <c>n =&gt; n.Author = Current.User.Id</c>.</param>
    /// <param name="operation">The opener's name, for its roles; filled in by the compiler.</param>
    /// <returns>The saved aggregate, once committed.</returns>
    protected static Task<TSelf> Create<[DynamicallyAccessedMembers(DataTrimming.Entity)] TSelf>(
        object draft, Action<TSelf> before, [CallerMemberName] string operation = "")
        where TSelf : Aggregate<TId>
    {
        ArgumentNullException.ThrowIfNull(before);
        return GeneratedDrafts.Open<TSelf>(operation, cancellationToken => GeneratedDrafts.Map<TSelf>(draft, cancellationToken), made =>
        {
            before(made);
            return Task.CompletedTask;
        }, draft);
    }

    /// <summary>
    ///     Creates a <typeparamref name="TSelf" /> from <paramref name="draft" />, awaits <paramref name="before" /> on it, and
    ///     saves it as one write, as <see cref="Create{TSelf}(object, string)" /> does.
    /// </summary>
    /// <typeparam name="TSelf">The aggregate created.</typeparam>
    /// <param name="draft">The draft: the generated <c>CreateRequest</c>, or a type of the app's own.</param>
    /// <param name="before">What the opener does to the new aggregate before it is saved, awaited inside the transaction.</param>
    /// <param name="operation">The opener's name, for its roles; filled in by the compiler.</param>
    /// <returns>The saved aggregate, once committed.</returns>
    protected static Task<TSelf> Create<[DynamicallyAccessedMembers(DataTrimming.Entity)] TSelf>(
        object draft, Func<TSelf, Task> before, [CallerMemberName] string operation = "")
        where TSelf : Aggregate<TId>
    {
        ArgumentNullException.ThrowIfNull(before);
        return GeneratedDrafts.Open(operation, cancellationToken => GeneratedDrafts.Map<TSelf>(draft, cancellationToken), before, draft);
    }

    /// <summary>
    ///     Saves the <typeparamref name="TSelf" /> <paramref name="build" /> makes inside the write's transaction, as one write:
    ///     the opener's roles asked, then built, its rules asked and saved, and handed back.
    /// </summary>
    /// <remarks>
    ///     For a create no draft maps: <c>public static Task&lt;DeliveryNote&gt; Create(DeliveryNoteDraft d, int hours) =&gt;
    ///     Create(async () =&gt; { var n = await Built(d); n.Take(await Unlinked(n, hours)); return n; });</c>.
    /// </remarks>
    /// <typeparam name="TSelf">The aggregate created.</typeparam>
    /// <param name="build">Builds the new aggregate, awaited inside the transaction.</param>
    /// <param name="operation">The opener's name, for its roles; filled in by the compiler.</param>
    /// <returns>The saved aggregate, once committed.</returns>
    protected static Task<TSelf> Create<[DynamicallyAccessedMembers(DataTrimming.Entity)] TSelf>(
        Func<Task<TSelf>> build, [CallerMemberName] string operation = "")
        where TSelf : Aggregate<TId>
    {
        ArgumentNullException.ThrowIfNull(build);
        return GeneratedDrafts.Open<TSelf>(operation, _ => build(), before: null);
    }

    /// <summary>
    ///     Saves the <typeparamref name="TSelf" /> <paramref name="build" /> makes inside the write's transaction, as one write,
    ///     as <see cref="Create{TSelf}(Func{Task{TSelf}}, string)" /> does — for a build that awaits nothing.
    /// </summary>
    /// <typeparam name="TSelf">The aggregate created.</typeparam>
    /// <param name="build">Builds the new aggregate: <c>() =&gt; new Supply { Note = note }</c>.</param>
    /// <param name="operation">The opener's name, for its roles; filled in by the compiler.</param>
    /// <returns>The saved aggregate, once committed.</returns>
    protected static Task<TSelf> Create<[DynamicallyAccessedMembers(DataTrimming.Entity)] TSelf>(
        Func<TSelf> build, [CallerMemberName] string operation = "")
        where TSelf : Aggregate<TId>
    {
        ArgumentNullException.ThrowIfNull(build);
        return GeneratedDrafts.Open<TSelf>(operation, _ => Task.FromResult(build()), before: null);
    }
#pragma warning restore CA1000

    /// <summary>
    ///     Writes <paramref name="draft" /> onto this aggregate through the mapping the generator writes: each draft member onto
    ///     the stored member of its name, a null optional written null, a member the draft does not name kept, and child rows
    ///     merged — a row with an id written onto that child, one without added, a child no row names removed.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         An aggregate opens its update with a public one-liner —
    ///         <c>public void Update(UpdateRequest r) =&gt; base.Update(r);</c> — and gets <c>X.Update(id, version, …)</c>.
    ///     </para>
    ///     <para>
    ///         A draft never writes the key, the tenant, the version or the stamps (<c>CreatedAt</c>, <c>UpdatedAt</c>,
    ///         <c>ArchivedAt</c>); naming one is an error at the build. A member it leaves out keeps the stored value on an
    ///         update, and the aggregate's own initializer on a create.
    ///     </para>
    /// </remarks>
    /// <param name="draft">The draft: the generated <c>UpdateRequest</c>, or a type of the app's own.</param>
    /// <exception cref="InvalidOperationException">
    ///     No mapping was generated for the aggregate, or its assembly is given read faces only.
    /// </exception>
    protected void Update(object draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ReadFacesOnlyWrites.Refuse(this, "Update(…)");
        GeneratedDrafts.Apply(this, draft);
    }

    /// <inheritdoc/>
    public void ClearDomainEvents() => _domainEvents?.Clear();

    // An aggregate archived already is refused a second archive: the generated X.Archive(id) says so to the one who asked.
    private protected override bool RefusesArchivingTwice => true;

    bool IStoredAggregate.IsStored => _stored;

    void IStoredAggregate.MarkStored() => _stored = true;

    bool IStoredAggregate.DeleteMarked => _deleteMarked;

    AttemptState IAttemptState.Before() => new(_stored, Version);

    void IAttemptState.Restore(AttemptState before) => (_stored, Version) = (before.Stored, before.Version);

    void IAttemptState.PutBack(IReadOnlyList<IEvent> events) => (_domainEvents ??= []).InsertRange(0, events);

    void IProjectionCarrier.Raise(IEvent projected) => Raise(projected);

    void IProjectionCarrier.Withdraw(Predicate<IEvent> projected) => _domainEvents?.RemoveAll(projected);
}
