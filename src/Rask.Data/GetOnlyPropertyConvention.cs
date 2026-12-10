using System.Collections;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     Maps the <c>{ get; }</c> auto-properties of an entity, and of a value object stored inside one, through the compiler's
///     backing field — loaded, saved and change-tracked like <c>{ get; private set; }</c>, in the same column.
/// </summary>
/// <remarks>
///     <para>
///         EF Core maps a property with a setter by convention and leaves one without a setter alone, since that is usually
///         computed. An auto-property with no setter is not computed: <c>public string Plate { get; }</c> is set where the
///         aggregate is built and never again, and the compiler keeps it in a field EF Core reads and writes directly. So the
///         one an <see cref="IEntity" /> declares is mapped as EF Core maps a settable one: a value its provider stores (a
///         string, a number, an enum, a <see cref="DateOnly" />, nullable or not) or one a conversion was configured for (a
///         typed id). A value object, a <see cref="BelongsTo{TTarget}" />, a <see cref="HasOne{TTarget}" /> or <see cref="BelongsToThrough{TTarget, TVia}" /> (never a column), a <see cref="Timestamp" /> and children are
///         mapped where they always were, and an expression-bodied property (<c>Display =&gt; …</c>) stays unmapped.
///     </para>
///     <para>
///         Added at convention strength: an <c>Ignore</c>, <c>[NotMapped]</c> or an entity's own configuration says otherwise.
///     </para>
/// </remarks>
/// <param name="typeMappings">The provider's type mappings, or null when the model is built without one.</param>
internal sealed class GetOnlyPropertyConvention(ITypeMappingSource? typeMappings)
    : IEntityTypeAddedConvention, IEntityTypeBaseTypeChangedConvention, IComplexPropertyAddedConvention
{
    public void ProcessEntityTypeAdded(
        IConventionEntityTypeBuilder entityTypeBuilder, IConventionContext<IConventionEntityTypeBuilder> context) =>
        MapEntity(entityTypeBuilder);

    public void ProcessEntityTypeBaseTypeChanged(
        IConventionEntityTypeBuilder entityTypeBuilder,
        IConventionEntityType? newBaseType,
        IConventionEntityType? oldBaseType,
        IConventionContext<IConventionEntityType> context)
    {
        if (entityTypeBuilder.Metadata.Builder is not null && entityTypeBuilder.Metadata.BaseType == newBaseType)
        {
            MapEntity(entityTypeBuilder);
        }
    }

    public void ProcessComplexPropertyAdded(
        IConventionComplexPropertyBuilder propertyBuilder, IConventionContext<IConventionComplexPropertyBuilder> context)
    {
        var complexType = propertyBuilder.Metadata.ComplexType;
        if (complexType.Builder is { } builder && IsEntityOwned(complexType))
        {
            Map(builder, complexType.ClrType);
        }
    }

    private void MapEntity(IConventionEntityTypeBuilder builder)
    {
        var clrType = builder.Metadata.ClrType;
        if (typeof(IEntity).IsAssignableFrom(clrType))
        {
            Map(builder, clrType);
        }
    }

    // The type's own properties and its bases' up to Rask's, or up to a base mapped as an entity of its own (which maps its
    // own): asked of the type that declares each, since a property read through a derived type has lost its base's private
    // setter and would look like `{ get; }`.
    private void Map(
        IConventionTypeBaseBuilder builder,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type clrType)
    {
        for (var type = clrType; type is not null && type != typeof(object) && !IsRaskDataBase(type); type = type.BaseType)
        {
            if (type != clrType && builder.Metadata.Model.FindEntityType(type) is not null)
            {
                break;
            }

            foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                MapProperty(builder, property);
            }
        }
    }

    private void MapProperty(IConventionTypeBaseBuilder builder, PropertyInfo property)
    {
        if (!IsGetOnlyAuto(property) || builder.Metadata.FindMember(property.Name) is not null ||
            builder.Metadata.IsIgnored(property.Name) || !MayBeScalar(property.PropertyType))
        {
            return;
        }

        // A currency or a country is a class stored as its code (MoneyColumnsConvention's converters), as a money's is; a
        // code declared in the app as its stored value (CodeColumnsConvention's).
        var mappedByType = typeMappings?.FindMapping(property.PropertyType) is not null ||
                           MoneyColumnsConvention.IsCode(property.PropertyType) ||
                           CodeKinds.Is(property.PropertyType);
        if ((!mappedByType && !property.PropertyType.IsValueType) || builder.Property(property) is not { Metadata: var added })
        {
            return;
        }

        // A struct with no mapping of its own is mapped only when a conversion was configured for it (a typed id). EF Core
        // reads and writes the compiler's field, as it does behind `{ get; private set; }`.
        if ((!mappedByType && added.GetValueConverter() is null && added.GetProviderClrType() is null) ||
            added.Builder.HasField("<" + property.Name + ">k__BackingField") is null)
        {
            builder.HasNoProperty(added);
        }
    }

    // Entity<TId> and Aggregate<TId>: their columns are the framework's, mapped where the traits ask for them.
    private static bool IsRaskDataBase(Type type) =>
        type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(Entity<>) || type.GetGenericTypeDefinition() == typeof(Aggregate<>));

    // `{ get; }`: the compiler wrote the getter and the field behind it, and nothing can set it after construction.
    private static bool IsGetOnlyAuto(PropertyInfo property) =>
        property is { SetMethod: null, GetMethod: { IsStatic: false } getter } &&
        property.GetIndexParameters().Length == 0 &&
        getter.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false) &&
        !property.IsDefined(typeof(NotMappedAttribute), inherit: true);

    // Never a collection, a reference to another row, or one of Rask's own reference shapes.
    private static bool MayBeScalar(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(string) || type == typeof(byte[]) ||
               (!typeof(IEnumerable).IsAssignableFrom(type) && !typeof(IEntity).IsAssignableFrom(type) &&
                !(type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(BelongsTo<>) || type.GetGenericTypeDefinition() == typeof(HasOne<>) || type.GetGenericTypeDefinition() == typeof(BelongsToThrough<,>))) && !type.IsInterface && !type.IsAbstract);
    }

    // A value object stored inside an entity's row, at any depth.
    private static bool IsEntityOwned(IConventionComplexType complexType) =>
        complexType.ComplexProperty.DeclaringType switch
        {
            IConventionEntityType entity => typeof(IEntity).IsAssignableFrom(entity.ClrType),
            IConventionComplexType outer => IsEntityOwned(outer),
            _ => false,
        };
}
