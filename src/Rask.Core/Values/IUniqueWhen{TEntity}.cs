using System.Linq.Expressions;

namespace Rask.Values;

/// <summary>
///     The rows a unique value is unique among — the index's filter:
///     <code>
///     public sealed partial record LiveCompany(int Value) : Integer(Value), IUnique&lt;Tenant&gt;, IUniqueWhen&lt;QueuedFile&gt;
///     {
///         public static Expression&lt;Func&lt;QueuedFile, bool&gt;&gt; When =&gt;
///             p =&gt; p.Api == QueuedFile.Distribution &amp;&amp; p.State == QueuedFileState.Waiting;
///     }
///     </code>
/// </summary>
/// <remarks>
///     The condition is the row's own columns compared with constants, joined by <c>&amp;&amp;</c> (RASK324), and the value is
///     held only by <typeparamref name="TEntity" /> (RASK327).
/// </remarks>
/// <typeparam name="TEntity">The entity whose rows the condition reads.</typeparam>
#pragma warning disable S2326 // the entity is the condition's, read by the generator
public interface IUniqueWhen<TEntity>
#pragma warning restore S2326
    where TEntity : class
{
    /// <summary>The rows the value is unique among.</summary>
    static abstract Expression<Func<TEntity, bool>> When { get; }
}
