namespace Rask.Values;

/// <summary>
///     A range no two rows share a moment of within what its type arguments name: the row's tenant
///     (<c>IExclusive&lt;Tenant&gt;</c>), an aggregate the row refers to or a child's parent (<c>IExclusive&lt;Vehicle&gt;</c>), or a
///     value the row holds in exactly one property (<c>IExclusive&lt;ChipCode&gt;</c>).
/// </summary>
/// <remarks>Every property of an aggregate or one of its children that holds the range gets the rule; see <see cref="IExclusive" />.</remarks>
/// <typeparam name="T1">Part 1 of what two rows must share to conflict: the tenant, an aggregate, or a value the row holds.</typeparam>
/// <typeparam name="T2">Part 2 of what two rows must share to conflict: the tenant, an aggregate, or a value the row holds.</typeparam>
/// <typeparam name="T3">Part 3 of what two rows must share to conflict: the tenant, an aggregate, or a value the row holds.</typeparam>
/// <typeparam name="T4">Part 4 of what two rows must share to conflict: the tenant, an aggregate, or a value the row holds.</typeparam>
#pragma warning disable CA1040, S2326 // a marker: the generator reads the type arguments, which make the rule's key
public interface IExclusive<T1, T2, T3, T4> : IExclusive;
#pragma warning restore CA1040, S2326
