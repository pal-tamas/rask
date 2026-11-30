using System.ComponentModel;
using System.Globalization;

namespace Rask.Data;

/// <summary>
///     A reference to another aggregate, across the border: the row stores only its id, and the aggregate it names is
///     never loaded, saved or tracked as part of this one.
/// </summary>
/// <remarks>
///     <code>
/// public sealed class Fueling : Aggregate&lt;FuelingId&gt;
/// {
///     public BelongsTo&lt;Vehicle&gt;? Vehicle { get; private set; }
///
///     public void Fill(VehicleId vehicle) =&gt; Vehicle = vehicle;   // from its id — or `Vehicle = vehicle`, or `= null`
/// }
///
/// VehicleId? id = fueling.Vehicle?.Id;                          // the id, typed: no query
/// var rows = await Fueling.Include(f =&gt; f.Vehicle).ThenInclude(v =&gt; v.Owner);   // the read face's navigation
///     </code>
///     <para>
///         Rask maps it as the one column a hand-written <c>VehicleId</c> had — of the vehicle's own key type, nullable when
///         the reference is (<c>BelongsTo&lt;Vehicle&gt;?</c>) and required when it is not — and as a relationship to the
///         vehicle's table that never cascades: deleting a vehicle a fueling still names is refused. Moving from that
///         hand-written <c>VehicleId</c> to a <c>BelongsTo</c> writes no migration.
///     </para>
///     <para>
///         It holds the id and nothing else: it never queries. Reading the vehicle is its read face's —
///         <c>Include</c> on a query, which is the read face's navigation of the same name. Changing it is that aggregate's
///         own write. A query of the aggregate compares it with an id: <c>Where(f =&gt; f.Vehicle == vehicleId)</c>.
///     </para>
/// </remarks>
/// <typeparam name="TAggregate">The aggregate referred to.</typeparam>
public readonly struct BelongsTo<TAggregate> : IEquatable<BelongsTo<TAggregate>>
    where TAggregate : class, IAggregate
{
    internal BelongsTo(object key) => Key = key;

    /// <summary>The referenced aggregate's id, boxed: what the generated <c>Id</c> unwraps. Read <c>Id</c> instead.</summary>
    /// <remarks>Null only on a required reference that was never set: <c>default</c>.</remarks>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public object? Key { get; }

    /// <summary>Two references to the same row: the same aggregate type and the same id.</summary>
    /// <param name="left">One reference.</param>
    /// <param name="right">The other.</param>
    public static bool operator ==(BelongsTo<TAggregate> left, BelongsTo<TAggregate> right) => left.Equals(right);

    /// <summary>References to different rows: see <see cref="op_Equality" />.</summary>
    /// <param name="left">One reference.</param>
    /// <param name="right">The other.</param>
    public static bool operator !=(BelongsTo<TAggregate> left, BelongsTo<TAggregate> right) => !left.Equals(right);

    /// <summary>The reference to <paramref name="aggregate" />: its id, and nothing else of it.</summary>
    /// <param name="aggregate">The aggregate referred to. It needs its id already, which a new one has from its factory.</param>
    /// <exception cref="ArgumentNullException"><paramref name="aggregate" /> is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="aggregate" /> has no id yet: an integer key before its insert.</exception>
#pragma warning disable CA2225 // the id's own conversion is generated into the typed id; Of(id) names it for a key of a plain type
    public static implicit operator BelongsTo<TAggregate>(TAggregate aggregate)
#pragma warning restore CA2225
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        return new BelongsTo<TAggregate>(KeyOf(aggregate));
    }

    /// <summary>The reference to <paramref name="aggregate" />, or none for none.</summary>
    /// <param name="aggregate">The aggregate referred to, or null.</param>
    /// <exception cref="InvalidOperationException"><paramref name="aggregate" /> has no id yet: an integer key before its insert.</exception>
#pragma warning disable CA2225 // see above
    public static implicit operator BelongsTo<TAggregate>?(TAggregate? aggregate)
#pragma warning restore CA2225
    {
        // An if, not ?:, whose null C# would convert through the operator above.
        if (aggregate is null)
        {
            return null;
        }

        return new BelongsTo<TAggregate>(KeyOf(aggregate));
    }

    /// <summary>Whether <paramref name="other" /> names the same row.</summary>
    /// <param name="other">The other reference.</param>
    public bool Equals(BelongsTo<TAggregate> other) => Equals(Key, other.Key);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is BelongsTo<TAggregate> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Key?.GetHashCode() ?? 0;

    /// <summary>The id, as the id prints itself: <c>42</c>, <c>3e18ad13-…</c>.</summary>
    public override string ToString() => Convert.ToString(Key, CultureInfo.InvariantCulture) ?? string.Empty;

    private static object KeyOf(TAggregate aggregate) =>
        (aggregate as IKeyedEntity)?.Key
        ?? throw new InvalidOperationException(
            $"This {typeof(TAggregate).Name} has no id yet, so nothing can refer to it: an integer key is the database's, given on its insert. Save it first, or refer to it by its id.");
}
