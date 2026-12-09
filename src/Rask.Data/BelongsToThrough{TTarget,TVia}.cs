namespace Rask.Data;

/// <summary>
///     Another aggregate's row this one reaches, read-only, through a link entity — the tank a pistol draws from, through the
///     tank's <c>TankPistol</c> row naming it. Read, never written from here.
/// </summary>
/// <remarks>
///     <code>
/// public sealed class Pistol : Entity&lt;PistolId&gt;
/// {
///     public BelongsToThrough&lt;Tank, TankPistol&gt; Tank { get; }
/// }
///
/// pistolRead.Tank?.Name                                   // the read face's single navigation
/// await Fueling.Where(f =&gt; f.Pistol.Tank!.Name == "T1");  // in a query: the link's join, in SQL
///     </code>
///     <para>
///         The second type argument names the path: <typeparamref name="TVia" /> holds a reference to this entity and one to
///         the target (or is a child of the target, as <c>TankPistol</c> is of <c>Tank</c>). It holds nothing and adds no
///         column, and a save never writes it: the link is kept by whoever owns it — the tank's <c>TankPistol</c> rows.
///         A link holding no such pair of references, or two, is RASK302.
///     </para>
///     <para>
///         The read face carries it as the target's read face, nullable — <c>PistolRead.Tank</c> is a <c>TankRead?</c> —
///         loaded with <c>Include(p =&gt; p.Tank)</c> and read in a <c>Where</c>, <c>Select</c> or <c>OrderBy</c> as the
///         join it stands for. Declared <c>{ get; }</c>: a setter is RASK302.
///     </para>
/// </remarks>
/// <typeparam name="TTarget">The entity read.</typeparam>
/// <typeparam name="TVia">The link entity it is read through.</typeparam>
public readonly struct BelongsToThrough<TTarget, TVia> : IEquatable<BelongsToThrough<TTarget, TVia>>
    where TTarget : class, IEntity
    where TVia : class, IEntity
{
    /// <summary>Every <c>BelongsToThrough</c> of one target and link is the same: it holds nothing.</summary>
    /// <param name="left">One.</param>
    /// <param name="right">The other.</param>
    public static bool operator ==(BelongsToThrough<TTarget, TVia> left, BelongsToThrough<TTarget, TVia> right) => left.Equals(right);

    /// <summary>Never true: see <see cref="op_Equality" />.</summary>
    /// <param name="left">One.</param>
    /// <param name="right">The other.</param>
    public static bool operator !=(BelongsToThrough<TTarget, TVia> left, BelongsToThrough<TTarget, TVia> right) => !left.Equals(right);

    /// <summary>True: a <c>BelongsToThrough</c> holds nothing to tell two apart.</summary>
    /// <param name="other">The other.</param>
    public bool Equals(BelongsToThrough<TTarget, TVia> other) => true;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is BelongsToThrough<TTarget, TVia>;

    /// <inheritdoc />
    public override int GetHashCode() => 0;

    /// <summary>The target's and the link's names: <c>HasOne Tank through TankPistol</c>.</summary>
    public override string ToString() => "HasOne " + typeof(TTarget).Name + " through " + typeof(TVia).Name;
}
