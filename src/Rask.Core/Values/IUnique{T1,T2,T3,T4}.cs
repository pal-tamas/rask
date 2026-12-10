namespace Rask.Values;

/// <summary>
///     A value no two rows hold within what its type arguments name: the row's tenant (<c>IUnique&lt;Tenant&gt;</c>, the type the aggregate's <c>IBelongsTo&lt;Tenant&gt;</c> names), an aggregate the row refers to (<c>IUnique&lt;Provider, Tenant&gt;</c>), or a child's parent (<c>IUnique&lt;Pump&gt;</c>).
///     <c>public sealed partial record LicensePlate(string Value) : Text(Value, MaxLength: 20), IUnique&lt;Tenant&gt;;</c>
/// </summary>
/// <remarks>Every property of an aggregate or one of its children that holds the value gets the unique index.</remarks>
/// <typeparam name="T1">Part 1 of what it is unique within: the tenant, an aggregate the row refers to, or a child's parent.</typeparam>
/// <typeparam name="T2">Part 2 of what it is unique within: the tenant, an aggregate the row refers to, or a child's parent.</typeparam>
/// <typeparam name="T3">Part 3 of what it is unique within: the tenant, an aggregate the row refers to, or a child's parent.</typeparam>
/// <typeparam name="T4">Part 4 of what it is unique within: the tenant, an aggregate the row refers to, or a child's parent.</typeparam>
#pragma warning disable CA1040, S2326 // a marker: the generator reads the type arguments, which make the index's key
public interface IUnique<T1, T2, T3, T4> : IUnique;
#pragma warning restore CA1040, S2326
