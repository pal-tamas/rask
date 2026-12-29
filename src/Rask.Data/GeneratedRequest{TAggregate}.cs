using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Rask.Core.Forms;
using Rask.Core.Messaging;
using Rask.Values;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     A form over a method of an aggregate. The build makes the form's model from the method's arguments, <c>Product.RepriceRequest</c>
///     from <c>Reprice</c>, and the method takes it back.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term>Write</term><description>What it is</description></listheader>
///         <item><term><c>new Product.CreateRequest()</c></term><description>an empty form; its numbers and dates start empty too</description></item>
///         <item><term><c>await Product.UpdateRequest.Of(id)</c></term><description>the form filled from the stored row</description></item>
///         <item><term><c>r.Price</c></term><description>an argument, held as typed, however wrong, until the method makes its value object</description></item>
///         <item><term><c>r.Lines</c></term><description>the rows of a <see cref="HasMany{TChild}">part</see>: a list you add to and remove from</description></item>
///         <item><term><c>Product.Update(id, r)</c></term><description>runs the method and saves</description></item>
///     </list>
///     <para>
///         <c>Create(CreateRequest r)</c> and <c>Update(UpdateRequest r)</c>, written as below, take every property a form may write. A
///         method of your own takes what it names.
///     </para>
///     <para><b>What the form asks by itself</b></para>
///     <para>
///         As a field is left, the method is tried on what the form holds, and what it would refuse is said under that field: value
///         objects, the aggregate's rules, a name taken. For somebody its <c>[Authorize]</c> does not admit the form is disabled.
///     </para>
///     <para><b>Saved by somebody else meanwhile</b></para>
///     <para>
///         If that changed nothing the form holds, the save goes through. If it did, the reader keeps what they typed, is told, and the
///         next press saves.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Copying the row into a class of your own for the form and back again. The request is that class, and its refusals already know
///         their fields.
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
///
///     public static Task<Product> Create(CreateRequest r) => Create<Product>(r);
///
///     public void Update(UpdateRequest r) => base.Update(r);
/// }
///
/// [Route("/products/new")]
/// public sealed partial class NewProduct : Component
/// {
///     private readonly Product.CreateRequest _new = new();
///
///     protected override Component? Render() =>
///         Ui.Form.Model(_new).OnSubmit(r => Product.Create(r))[r => [
///             Ui.Field.Bind(() => r.Name).Label("Name"),
///             Ui.Field.Bind(() => r.Price).Label("Price"),
///             Ui.Button.Submit["Save"]
///         ]];
/// }
///
/// [Route("/products/{Id}")]
/// public sealed partial class EditProduct : Component
/// {
///     public ProductId Id { get; set; }
///
///     private Query<Product.UpdateRequest> Model => Query(() => Product.UpdateRequest.Of(Id));
///
///     protected override Component? Render() =>
///         Ui.Form.Model(Model).OnSubmit(r => Product.Update(Id, r))[r => [
///             Ui.Field.Bind(() => r.Name).Label("Name"),
///             Ui.Field.Bind(() => r.Price).Label("Price"),
///             Ui.Button.Submit["Save"]
///         ]];
/// }
///     ]]></code>
/// </example>
/// <page address="requests" title="Forms over an aggregate" group="Frontend" order="11" description="The build makes a form's model from the arguments of an aggregate's method, fills it from the stored row and says every refusal under its field." steps="none" search="Forms over EF Core entities, generated from C# methods" />
/// <typeparam name="TAggregate">The aggregate the method changes.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class GeneratedRequest<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>
    where TAggregate : class, IAggregate
{
    // A row written all the time is told to the reader after this many, rather than raced for ever.
    private const int MostResubmits = 3;

    private readonly IStoredFields _request;
    private readonly Func<TAggregate, IStoredFields> _filled;

    // The version the running try found and took for unchanged, or null before it has.
    private RowVersion? _admitted;

    /// <summary>Wraps the request an entry was called with.</summary>
    /// <param name="request">The request.</param>
    /// <param name="version">The version it says it was read at, or null.</param>
    /// <param name="filled">Reads a request of its type off the aggregate, as <c>Of(id)</c> does.</param>
    public GeneratedRequest(IStoredFields request, RowVersion? version, Func<TAggregate, IStoredFields> filled)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(filled);
        (_request, Version, _filled) = (request, version, filled);
    }

    /// <summary>The version the request says it was read at, or null.</summary>
    internal RowVersion? Version { get; private set; }

    /// <summary>Whether it was read off the aggregate keyed <paramref name="key" />, at the version it still says.</summary>
    internal bool WasReadOff(object key) =>
        RequestReading.Of(_request) is { } reading && reading.Version == Version && Equals(reading.Key, key);

    /// <summary>Whether the aggregate <paramref name="stored" /> now is what the request was read as: what its load asks.</summary>
    internal bool Admits(TAggregate stored)
    {
        var admits = IsAsRead(stored);
        _admitted = admits ? VersionOf(stored) : null;
        return admits;
    }

    /// <summary>
    ///     Runs the entry, trying it again while saves of what the request does not hold land between its read and its write.
    /// </summary>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="page">The page whose event called the entry, or null.</param>
    /// <param name="write">One try, handing the aggregate it saved to the array.</param>
    /// <param name="cancellationToken">Cancels the entry.</param>
    internal async Task<T> Written<T>(object key, IPageVersions? page, Func<TAggregate?[], Task<T>> write, CancellationToken cancellationToken)
    {
        // Inside a transaction of the caller's a try that was refused as it wrote is part of it: it is not made again there.
        var alone = AmbientTransaction.Current is null;
        var resubmits = 0;
        while (true)
        {
            var saved = new TAggregate?[1];
            _admitted = null;
            try
            {
                var result = await write(saved).ConfigureAwait(false);
                if (page is not null)
                {
                    Follow(key, saved[0], alone);
                }

                return result;
            }
            catch (Stale stale) when (!stale.Reread)
            {
                var stored = await GeneratedModelWrites.FindUnnoted<TAggregate>(key, cancellationToken).ConfigureAwait(false)
                             ?? throw StaleWrite.Gone(stale);
                if (_admitted == VersionOf(stored))
                {
                    // Another aggregate the entry writes was refused, not the request's own.
                    throw;
                }

                // A refusal the step itself explains on the aggregate as it now stands would only be met again.
                if (alone && resubmits < MostResubmits && stale.InnerException is not Stale && IsAsRead(stored))
                {
                    resubmits++;
                    continue;
                }

                if (page is null)
                {
                    throw;
                }

                SpawnedWork.OnceOver(_ => MoveOn(key, stored, alone));
                page.Refused(typeof(TAggregate), key, VersionOf(stored));
                throw ChangedMeanwhile.Reread(stale);
            }
        }
    }

    /// <summary>Tells the form that holds the request which version the entry saved it at.</summary>
    internal void NoteSaved(TAggregate? saved)
    {
        if (saved is IStoredAggregate { DeleteMarked: false } stored)
        {
            SavedRequests.Note(_request, stored.Version);
        }
    }

    private static RowVersion? VersionOf(TAggregate aggregate) => (aggregate as IStoredAggregate)?.Version;

    private bool IsAsRead(TAggregate stored)
    {
        var reading = RequestReading.Of(_request)!;
        var sameVersion = VersionOf(stored) == reading.Version;
        if (sameVersion && reading.Committed)
        {
            return true;
        }

        // A value the request cannot be read — a secret, a file — is one whose change nobody would see: given, it counts as changed.
        return StoredFields.Of(_filled(stored))!.ShowsAs(reading.Fields)
               && (sameVersion || reading.Fields.GivesAs(StoredFields.Of(_request)!));
    }

    // The reader is told what is stored now: their next try is checked against it.
    private void MoveOn(object key, TAggregate stored, bool committed)
    {
        var now = _filled(stored);
        (Version, _request.Version) = (now.Version, now.Version);
        RequestReading.Remember(_request, new RequestReading(key, now.Version, StoredFields.Of(now)!, committed));
    }

    // Saved from a page: the page may submit the same request again. One that holds just what is stored now is read as such,
    // and any other — a new row has no id in it yet, and would be added twice — is held to the version it was read at.
    private void Follow(object key, TAggregate? saved, bool committed)
    {
        NoteSaved(saved);
        if (committed && saved is IStoredAggregate { DeleteMarked: false } && StoredFields.Of(_filled(saved))!.IsAs(StoredFields.Of(_request)!))
        {
            MoveOn(key, saved, committed: true);
        }
        else
        {
            var before = RequestReading.Of(_request);
            RequestReading.Forget(_request);
            SpawnedWork.OnceOver(over =>
            {
                // Rolled back with the transaction it was saved in: the request is what it was before the save.
                if (!over && before is not null)
                {
                    RequestReading.Remember(_request, before);
                }
            });
        }
    }
}
