using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     The ids of other aggregates an operation entry is handed — <c>VehicleId vehicle</c>, <c>IReadOnlyList&lt;ProductId&gt;
///     products</c>, the <c>YardId</c> of each row of a list — which the entry asks are there, in the tenant in flight,
///     before the step runs: ONE query per aggregate they name, and a failure under the parameter for each that is not
///     (<c>Products[2]</c>, <c>Parts[1].Yard</c>), in the sentence a missing reference has.
/// </summary>
/// <remarks>
///     <para>
///         Called by generated code, which lives in the application's assembly and so cannot reach an <c>internal</c>
///         member. Not an API to write against: an operation that takes another aggregate's typed id asks this by itself.
///     </para>
///     <para>
///         An id is of an aggregate when the model has an aggregate keyed by its type; any other (a child's own id) is not
///         asked. A null one is not asked. A row of another tenant's counts as missing, and is told the same, so the answer
///         never says another tenant has it. The save does not ask again for an id found here: a reference it sets to one
///         is the one this read.
///     </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class GivenIds
{
    // The ids the operation in flight found, so the save's reference check does not ask for them again.
    private static readonly AsyncLocal<GivenIds?> InFlight = new();

    // The aggregate each id type keys, per model; null for a type no aggregate is keyed by.
    private static readonly ConditionalWeakTable<IModel, ConcurrentDictionary<Type, IEntityType?>> Keyed = [];

    private readonly List<(Type Type, string Field, object Value)> _ids = [];
    private readonly HashSet<string> _found = new(StringComparer.Ordinal);
    private Dictionary<string, string>? _names;

    /// <summary>
    ///     What the ids under <paramref name="field" /> are called in the sentence of one that is not there: the
    ///     parameter's <c>[Display(Name = …)]</c> — or the aggregate property's it writes — so the form's label and the
    ///     sentence say one word ("Nincs ilyen jármű."). An id list's (<c>Products[2]</c>) is its parameter's.
    /// </summary>
    /// <param name="field">The parameter's field: <c>Vehicle</c>, or a row's member: <c>Parts[1].Yard</c>.</param>
    /// <param name="name">The name, or null for none: the aggregate's type name in words is said then.</param>
    /// <returns>The same ids, for the next.</returns>
    public GivenIds Named(string field, string? name)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (name is { Length: > 0 })
        {
            (_names ??= new Dictionary<string, string>(StringComparer.Ordinal))[field] = name;
        }

        return this;
    }

    /// <summary>One id, told under <paramref name="field" />.</summary>
    /// <typeparam name="TId">The typed id.</typeparam>
    /// <param name="field">The parameter's field: <c>Vehicle</c>.</param>
    /// <param name="id">The id handed to the entry.</param>
    /// <returns>The same ids, for the next.</returns>
    public GivenIds One<TId>(string field, TId id)
        where TId : struct
    {
        ArgumentNullException.ThrowIfNull(field);
        _ids.Add((typeof(TId), field, id));
        return this;
    }

    /// <summary>One id that may be left out: none is not asked.</summary>
    /// <typeparam name="TId">The typed id.</typeparam>
    /// <param name="field">The parameter's field: <c>Vehicle</c>.</param>
    /// <param name="id">The id handed to the entry, or null.</param>
    /// <returns>The same ids, for the next.</returns>
    public GivenIds One<TId>(string field, TId? id)
        where TId : struct =>
        id is { } given ? One(field, given) : this;

    /// <summary>A list of ids, each told under its place: <c>Products[2]</c>.</summary>
    /// <typeparam name="TId">The typed id.</typeparam>
    /// <param name="field">The parameter's field: <c>Products</c>.</param>
    /// <param name="ids">The ids handed to the entry, or null.</param>
    /// <returns>The same ids, for the next.</returns>
    public GivenIds Many<TId>(string field, IEnumerable<TId>? ids)
        where TId : struct
    {
        ArgumentNullException.ThrowIfNull(field);
        var at = 0;
        foreach (var id in ids ?? [])
        {
            One(field + "[" + at++.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]", id);
        }

        return this;
    }

    /// <summary>A list of ids that may hold a null, which is not asked.</summary>
    /// <typeparam name="TId">The typed id.</typeparam>
    /// <param name="field">The parameter's field: <c>Products</c>.</param>
    /// <param name="ids">The ids handed to the entry, or null.</param>
    /// <returns>The same ids, for the next.</returns>
    public GivenIds Many<TId>(string field, IEnumerable<TId?>? ids)
        where TId : struct
    {
        ArgumentNullException.ThrowIfNull(field);
        var at = 0;
        foreach (var id in ids ?? [])
        {
            One(field + "[" + at++.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]", id);
        }

        return this;
    }

    /// <summary>The ids each row of a list holds, each told under its row: <c>Parts[1].Yard</c>.</summary>
    /// <typeparam name="TRow">What a row is.</typeparam>
    /// <param name="field">The parameter's field: <c>Parts</c>.</param>
    /// <param name="rows">The rows handed to the entry, or null.</param>
    /// <param name="each">Adds a row's ids, given the row and its place (<c>Parts[1].</c>).</param>
    /// <returns>The same ids, for the next.</returns>
    public GivenIds Rows<TRow>(string field, IEnumerable<TRow>? rows, Action<GivenIds, TRow, string> each)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(each);
        var at = 0;
        foreach (var row in rows ?? [])
        {
            var place = field + "[" + at++.ToString(System.Globalization.CultureInfo.InvariantCulture) + "].";
            if (row is not null)
            {
                each(this, row, place);
            }
        }

        return this;
    }

    /// <summary>
    ///     Makes these the ids of the operation in flight, so its save does not ask for them again. Called from the
    ///     operation's own flow — not an async method of its own, whose change would end with it.
    /// </summary>
    internal static void Enter(GivenIds? given) => InFlight.Value = given;

    /// <summary>Whether the operation in flight found a row of <paramref name="principal" /> with <paramref name="values" />.</summary>
    internal static bool WasFound(IReadOnlyEntityType principal, object?[] values) =>
        InFlight.Value is { _found.Count: > 0 } given && given._found.Contains(Found(principal, values));

    /// <summary>Refuses the operation, under each parameter, when an id it was handed names no row the tenant reads.</summary>
    /// <exception cref="UnprocessableContent">One does.</exception>
    internal async Task RefuseMissingAsync(CancellationToken cancellationToken)
    {
        if (await MissingAsync(cancellationToken).ConfigureAwait(false) is { Count: > 0 } missing)
        {
            throw new FieldsRefused(missing);
        }
    }

    /// <summary>A failure under each parameter whose id names no row the tenant in flight reads; empty when all do.</summary>
    internal async Task<List<FieldFailure>> MissingAsync(CancellationToken cancellationToken)
    {
        if (_ids.Count == 0)
        {
            return [];
        }

        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);

        var failures = new List<FieldFailure>();
        foreach (var ofType in _ids.GroupBy(static id => id.Type))
        {
            if (AggregateKeyedBy(context.Model, ofType.Key) is not { } aggregate ||
                (TenantParents.IsPartitioned(aggregate.ClrType) && (TenantInFlight.IsAcrossTenants || TenantInFlight.IsUnresolved)))
            {
                continue;
            }

            var key = aggregate.FindPrimaryKey()!;
            var missing = await ReferencedTenantCheck.MissingAsync(
                    context, key, [.. ofType.Select(static id => new object?[] { id.Value })], cancellationToken)
                .ConfigureAwait(false);

            foreach (var (_, field, value) in ofType)
            {
                if (missing.Contains(ReferencedTenantCheck.Joined([value])))
                {
                    failures.Add(new FieldFailure(ReferencedTenantCheck.SentenceOf(aggregate, NameOf(field), IsOfAList(field)), [field]));
                }
                else
                {
                    _found.Add(Found(aggregate, [value]));
                }
            }
        }

        return failures;
    }

    // The name `Products[2]` is said under: its own, else its list's (`Products`).
    private string? NameOf(string field)
    {
        if (_names is null)
        {
            return null;
        }

        if (_names.TryGetValue(field, out var name))
        {
            return name;
        }

        return IsOfAList(field) && field.LastIndexOf('[') is > 0 and var at && _names.TryGetValue(field[..at], out var listed) ? listed : null;
    }

    private static bool IsOfAList(string field) => field.EndsWith(']');

    private static IEntityType? AggregateKeyedBy(IModel model, Type id) =>
        Keyed.GetOrCreateValue(model).GetOrAdd(id, static (type, model) => model.GetEntityTypes().FirstOrDefault(entity =>
            entity.BaseType is null &&
            typeof(IAggregate).IsAssignableFrom(entity.ClrType) &&
            entity.FindPrimaryKey() is { Properties: [var only] } &&
            only.ClrType == type), model);

    private static string Found(IReadOnlyEntityType principal, object?[] values) =>
        principal.ClrType.FullName + "\u001e" + ReferencedTenantCheck.Joined(values);
}
