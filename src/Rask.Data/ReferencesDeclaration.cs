using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     One <see cref="References{TTarget}" /> property, as generated code declared it: the entity holding it, its name, the
///     column it is mapped to (<c>VehicleId</c>, of the referenced aggregate's key type) and how that column's value is read
///     off the reference and written back into it — or one computed reference, an expression-bodied getter whose column the
///     database computes from <see cref="Value" /> and nothing writes.
/// </summary>
internal sealed class ReferencesDeclaration(
    Type entity,
    Type aggregate,
    Type key,
    string property,
    bool optional,
    Func<object, object?> read,
    Action<object, object?> write,
    Func<EntityTypeBuilder, bool, ReferenceCollectionBuilder?> map,
    LambdaExpression? value = null)
{
    /// <summary>The suffix of the column's name: <c>Vehicle</c> → <c>VehicleId</c>.</summary>
    public const string KeySuffix = "Id";

    /// <summary>The entity that declares the reference.</summary>
    public Type Entity { get; } = entity;

    /// <summary>The aggregate, or the child of another aggregate, referred to.</summary>
    public Type Aggregate { get; } = aggregate;

    /// <summary>The column's CLR type: the aggregate's key type, nullable when the reference is optional.</summary>
    public Type Key { get; } = key;

    /// <summary>The reference's name: <c>Vehicle</c>.</summary>
    public string Property { get; } = property;

    /// <summary>The column's property: <c>VehicleId</c>.</summary>
    public string KeyName { get; } = property + KeySuffix;

    /// <summary>Whether the reference may be empty.</summary>
    public bool Optional { get; } = optional;

    /// <summary>The key the reference holds, boxed; the key type's default for a required one never set.</summary>
    public Func<object, object?> Read { get; } = read;

    /// <summary>Writes a key read from the row back into the reference.</summary>
    public Action<object, object?> Write { get; } = write;

    /// <summary>
    ///     Maps the column on the entity's builder; with <c>true</c>, the relationship to the aggregate too, whether the model
    ///     maps the aggregate yet or not. Answers the relationship, when there is one.
    /// </summary>
    public Func<EntityTypeBuilder, bool, ReferenceCollectionBuilder?> Map { get; } = map;

    /// <summary>
    ///     What a computed reference's getter computes — <c>f =&gt; f.ModifiedPistol ?? f.OriginalPistol</c> — or null for one
    ///     the row holds.
    /// </summary>
    public LambdaExpression? Value { get; } = value;

    /// <summary>Whether the column is one the database computes from the getter's body, never written.</summary>
    public bool IsComputed => Value is not null;
}
