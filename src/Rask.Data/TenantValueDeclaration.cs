using System.Diagnostics.CodeAnalysis;

namespace Rask.Data;

/// <summary>
///     One <see cref="PerTenant{TAggregate}" /> property, as generated code declared it: the shared aggregate holding it,
///     its name, the column of the sharing table it is kept in (<c>CategoryId</c>, of the referenced aggregate's key type,
///     nullable) and how that column's value is read off the reference and written back into it.
/// </summary>
internal sealed class TenantValueDeclaration(
    [DynamicallyAccessedMembers(DataTrimming.Entity)] Type entity,
    [DynamicallyAccessedMembers(DataTrimming.Entity)] Type aggregate,
    Type key,
    string property,
    Func<object, object?> read,
    Action<object, object?> write)
{
    /// <summary>The shared aggregate that declares the reference.</summary>
    [DynamicallyAccessedMembers(DataTrimming.Entity)]
    public Type Entity { get; } = entity;

    /// <summary>The aggregate referred to.</summary>
    [DynamicallyAccessedMembers(DataTrimming.Entity)]
    public Type Aggregate { get; } = aggregate;

    /// <summary>The column's CLR type: the referenced aggregate's key type, nullable.</summary>
    public Type Key { get; } = key;

    /// <summary>The reference's name: <c>Category</c>.</summary>
    public string Property { get; } = property;

    /// <summary>The column on the sharing table: <c>CategoryId</c>.</summary>
    public string KeyName { get; } = property + BelongsToDeclaration.KeySuffix;

    /// <summary>The key the reference holds, boxed, or null for none.</summary>
    public Func<object, object?> Read { get; } = read;

    /// <summary>Writes a key read from the sharing row back into the reference; null clears it.</summary>
    public Action<object, object?> Write { get; } = write;
}
