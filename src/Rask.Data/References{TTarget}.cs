using System.ComponentModel;
using System.Globalization;

namespace Rask.Data;

/// <summary>
///     A reference to another aggregate — or to an entity inside another aggregate — across the border: the row stores only
///     its id, and the row it names is never loaded, saved or tracked as part of this one.
/// </summary>
/// <remarks>
///     <code>
/// public sealed class Fueling : Aggregate&lt;FuelingId&gt;
/// {
///     public References&lt;Vehicle&gt;? Vehicle { get; private set; }
///
///     public void Fill(VehicleId vehicle) =&gt; Vehicle = vehicle;   // from its id — or `Vehicle = vehicle`, or `= null`
/// }
///
/// VehicleId? id = fueling.Vehicle?.Id;                          // the id, typed: no query
/// var rows = await Fueling.Include(f =&gt; f.Vehicle).ThenInclude(v =&gt; v.Owner);   // the read face's navigation
///     </code>
///     <para>
///         Rask maps it as the one column a hand-written <c>VehicleId</c> had — of the vehicle's own key type, nullable when
///         the reference is (<c>References&lt;Vehicle&gt;?</c>) and required when it is not — and as a relationship to the
///         vehicle's table that never cascades: deleting a vehicle a fueling still names is refused. Moving from that
///         hand-written <c>VehicleId</c> to a <c>References</c> writes no migration.
///     </para>
///     <para>
///         It holds the id and nothing else: it never queries. Reading the vehicle is its read face's —
///         <c>Include</c> on a query, which is the read face's navigation of the same name. Changing it is that aggregate's
///         own write. A query of the aggregate compares it with an id: <c>Where(f =&gt; f.Vehicle == vehicleId)</c>.
///     </para>
///     <para>
///         The target may be a child of another aggregate — <c>References&lt;GasRefund&gt;? HeldBy</c>, a refund its case
///         holds — and is mapped the same way: a foreign key to the child's table that refuses the delete of a row still
///         named. Changing that child stays its own aggregate's write; reading it is its read face's <c>Include</c>.
///     </para>
/// </remarks>
/// <typeparam name="TTarget">The aggregate, or the entity inside another aggregate, referred to.</typeparam>
public readonly struct References<TTarget> : IEquatable<References<TTarget>>, IHeldReference
    where TTarget : class, IEntity
{
    internal References(object key) => Key = key;

    /// <summary>The referenced row's id, boxed: what the generated <c>Id</c> unwraps. Read <c>Id</c> instead.</summary>
    /// <remarks>Null only on a required reference that was never set: <c>default</c>.</remarks>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public object? Key { get; }

    /// <summary>Two references to the same row: the same type and the same id.</summary>
    /// <param name="left">One reference.</param>
    /// <param name="right">The other.</param>
    public static bool operator ==(References<TTarget> left, References<TTarget> right) => left.Equals(right);

    /// <summary>References to different rows: see <see cref="op_Equality" />.</summary>
    /// <param name="left">One reference.</param>
    /// <param name="right">The other.</param>
    public static bool operator !=(References<TTarget> left, References<TTarget> right) => !left.Equals(right);

    /// <summary>The reference to <paramref name="target" />: its id, and nothing else of it.</summary>
    /// <param name="target">The row referred to. It needs its id already, which a new one has from its factory.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target" /> is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="target" /> has no id yet: an integer key before its insert.</exception>
#pragma warning disable CA2225 // the id's own conversion is generated into the typed id; Of(id) names it for a key of a plain type
    public static implicit operator References<TTarget>(TTarget target)
#pragma warning restore CA2225
    {
        ArgumentNullException.ThrowIfNull(target);
        return new References<TTarget>(KeyOf(target));
    }

    /// <summary>The reference to <paramref name="target" />, or none for none.</summary>
    /// <param name="target">The row referred to, or null.</param>
    /// <exception cref="InvalidOperationException"><paramref name="target" /> has no id yet: an integer key before its insert.</exception>
#pragma warning disable CA2225 // see above
    public static implicit operator References<TTarget>?(TTarget? target)
#pragma warning restore CA2225
    {
        // An if, not ?:, whose null C# would convert through the operator above.
        if (target is null)
        {
            return null;
        }

        return new References<TTarget>(KeyOf(target));
    }

    /// <summary>Whether <paramref name="other" /> names the same row.</summary>
    /// <param name="other">The other reference.</param>
    public bool Equals(References<TTarget> other) => Equals(Key, other.Key);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is References<TTarget> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Key?.GetHashCode() ?? 0;

    /// <summary>The id, as the id prints itself: <c>42</c>, <c>3e18ad13-…</c>.</summary>
    public override string ToString() => Convert.ToString(Key, CultureInfo.InvariantCulture) ?? string.Empty;

    private static object KeyOf(TTarget target) =>
        (target as IKeyedEntity)?.Key
        ?? throw new InvalidOperationException(
            $"This {typeof(TTarget).Name} has no id yet, so nothing can refer to it: an integer key is the database's, given on its insert. Save it first, or refer to it by its id.");
}
