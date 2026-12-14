namespace Rask.Data;

/// <summary>
///     A deleted row is kept, stamped with <c>DeletedAt</c>, and every read of the app hides it; a test's
///     <c>X.IgnoreQueryFilters()</c> (Rask.Testing.Data) lists it again.
/// </summary>
/// <remarks>
///     <para>
///         On an aggregate root it is what its delete does — <c>public new void Delete() =&gt; base.Delete();</c>, which
///         opts the root into deletion — the stamp instead of the delete. A root that declares no public <c>Delete()</c>
///         is never deleted, stamped or otherwise.
///     </para>
///     <para>
///         On a child — <c>VirtualTank : Entity&lt;VirtualTankId&gt;, ISoftDeletes</c> — it is what its aggregate lets go
///         of: removed from its parent's collection by <c>Set</c>, <c>Remove</c> or a list's own, the row stays. What
///         points at it still does, and a unique index over it still counts it, so a name it held stays taken. Every
///         read hides it — the aggregate's load and the child's read face — and what it holds stays with it.
///     </para>
/// </remarks>
#pragma warning disable CA1040 // a marker: the interface IS the declaration, read by the generator
public interface ISoftDeletes;
#pragma warning restore CA1040
