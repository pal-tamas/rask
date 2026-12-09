using System;
using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>One property of an entity that its generated model carries.</summary>
internal sealed class ModelMember(IPropertySymbol property, ModelMemberRole role, ModelWriteKind? write, ModelValueObject? valueObject)
{
    /// <summary>The entity's property; the model's property has the same name.</summary>
    public IPropertySymbol Property { get; } = property;

    /// <summary>The part it plays.</summary>
    public ModelMemberRole Role { get; } = role;

    /// <summary>How it is written back. Null only for <see cref="ModelMemberRole.Version" />, which never is.</summary>
    public ModelWriteKind? Write { get; } = write;

    /// <summary>The nested model standing in for a value object, or null for a plain value.</summary>
    public ModelValueObject? ValueObject { get; } = valueObject;

    /// <summary>
    ///     The type the model holds the member as, before the model makes it nullable: the property's own, for a
    ///     <c>BelongsTo&lt;Vehicle&gt;</c> the vehicle's key type, and for a <c>Unique&lt;DriverName&gt;</c> the name it wraps.
    /// </summary>
    public ITypeSymbol Type { get; private init; } = UniqueShape.ValueOrSelf(property.Type);

    /// <summary>
    ///     The name the store knows the member by: the property itself, or for a <c>BelongsTo&lt;Vehicle&gt; Vehicle</c> the
    ///     column <c>VehicleId</c> it is mapped to.
    /// </summary>
    public string Stored { get; private init; } = property.Name;

    /// <summary>Whether it is a <c>BelongsTo</c>, carried as the id of the row it names.</summary>
    public bool IsReference { get; private init; }

    /// <summary>Whether the property is declared nullable (<c>?</c>).</summary>
    public bool Nullable => Property.Type.NullableAnnotation == NullableAnnotation.Annotated;

    /// <summary>
    ///     A <c>public BelongsTo&lt;Vehicle&gt;? Vehicle { get; private set; }</c>, carried as <paramref name="key" /> — the
    ///     vehicle's key type — under the reference's own name, and written back as the reference that id makes.
    /// </summary>
    /// <param name="property">The declared reference.</param>
    /// <param name="key">The key type of the aggregate it names.</param>
    /// <param name="write">How the reference is written: its setter.</param>
    public static ModelMember Reference(IPropertySymbol property, ITypeSymbol key, ModelWriteKind write) =>
        new(property, ModelMemberRole.Value, write, null)
        {
            Type = key,
            Stored = BelongsToShape.KeyName(property),
            IsReference = true,
        };
}
