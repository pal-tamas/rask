using System.Linq.Expressions;

namespace Rask.Values;

/// <summary>
///     The rows an exclusive range is held among — the rule's filter:
///     <code>
///     public sealed partial record HeldPeriod(DateTime From, DateTime? To) : Range(From, To), IExclusive&lt;ChipCode&gt;, IExclusiveWhen&lt;Chip&gt;
///     {
///         public static Expression&lt;Func&lt;Chip, bool&gt;&gt; When =&gt; c =&gt; c.DriverId != null;
///     }
///     </code>
/// </summary>
/// <remarks>
///     The condition is the row's own columns compared with constants, joined by <c>&amp;&amp;</c> (RASK324), and the range is
///     held only by <typeparamref name="TEntity" /> (RASK327).
/// </remarks>
/// <typeparam name="TEntity">The entity whose rows the condition reads.</typeparam>
#pragma warning disable S2326 // the entity is the condition's, read by the generator
public interface IExclusiveWhen<TEntity>
#pragma warning restore S2326
    where TEntity : class
{
    /// <summary>The rows the range is held among.</summary>
    static abstract Expression<Func<TEntity, bool>> When { get; }
}
