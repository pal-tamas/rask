using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

public static partial class ValueObjectColumn
{
    private const DynamicallyAccessedMemberTypes UniqueKept =
        DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties;

    // What EF Core's default comparer of a value reads.
    private const DynamicallyAccessedMemberTypes Compared = DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties;

    /// <summary>
    ///     Stores a <c>Unique&lt;T&gt;</c> property of a one-value value object as that value's column — the very column
    ///     <c>T</c> would have, its length and precision included. Called by generated code.
    /// </summary>
    /// <typeparam name="TUnique">The property's type: <c>Unique&lt;DriverName&gt;</c>, <c>Unique&lt;PistolNumber, Pump&gt;</c>.</typeparam>
    /// <typeparam name="TValueObject">The value object it wraps.</typeparam>
    /// <typeparam name="TValue">The value the value object holds, which is the column's.</typeparam>
    /// <param name="property">The entity's property.</param>
    /// <param name="value">Reads the one value — <c>v =&gt; v.Value</c>.</param>
    /// <param name="facets">The length, precision and scale the value object declares.</param>
    /// <returns>The same builder.</returns>
    public static PropertyBuilder MapUnique<[DynamicallyAccessedMembers(UniqueKept)] TUnique,
        [DynamicallyAccessedMembers(Kept)] TValueObject, TValue>(
        PropertyBuilder property, Expression<Func<TValueObject, TValue>> value, ValueFacets facets)
        where TUnique : Unique<TValueObject>
        where TValueObject : notnull
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(value);

        var (converter, comparer) = Conversion(value);
        Wrapped<TUnique, TValueObject, TValue>(property, converter, comparer);
        Declare(facets, property.Metadata, length => property.HasMaxLength(length), (precision, scale) => property.HasPrecision(precision, scale));
        return property;
    }

    /// <summary>
    ///     Stores a <c>Unique&lt;T&gt;</c> property of a typed id as the id's column, through the id's own converter. Called
    ///     by generated code.
    /// </summary>
    /// <typeparam name="TUnique">The property's type: <c>Unique&lt;CompanyId&gt;</c>.</typeparam>
    /// <typeparam name="TId">The id it wraps.</typeparam>
    /// <typeparam name="TValue">The value the id is stored as.</typeparam>
    /// <param name="property">The entity's property.</param>
    /// <param name="converter">The id's converter, which the model registers for every column of the id.</param>
    /// <returns>The same builder.</returns>
    public static PropertyBuilder MapUnique<[DynamicallyAccessedMembers(UniqueKept)] TUnique, [DynamicallyAccessedMembers(Compared)] TId, TValue>(
        PropertyBuilder property, ValueConverter<TId, TValue> converter)
        where TUnique : Unique<TId>
        where TId : notnull
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(converter);

        Wrapped<TUnique, TId, TValue>(property, converter, (ValueComparer<TId>)ValueComparer.CreateDefault<TId>(favorStructuralComparisons: false));
        return property;
    }

    /// <summary>Stores a <c>Unique&lt;T&gt;</c> property of a plain value — a number, a text — as that value's column. Called by generated code.</summary>
    /// <typeparam name="TUnique">The property's type: <c>Unique&lt;string&gt;</c>.</typeparam>
    /// <typeparam name="TValue">The value it wraps, which is the column's.</typeparam>
    /// <param name="property">The entity's property.</param>
    /// <returns>The same builder.</returns>
    public static PropertyBuilder MapUnique<[DynamicallyAccessedMembers(UniqueKept)] TUnique, [DynamicallyAccessedMembers(Compared)] TValue>(PropertyBuilder property)
        where TUnique : Unique<TValue>
        where TValue : notnull
    {
        ArgumentNullException.ThrowIfNull(property);

        Wrapped<TUnique, TValue, TValue>(
            property, new ValueConverter<TValue, TValue>(static v => v, static v => v), (ValueComparer<TValue>)ValueComparer.CreateDefault<TValue>(favorStructuralComparisons: false));
        return property;
    }

    private static void Wrapped<[DynamicallyAccessedMembers(UniqueKept)] TUnique, T, TValue>(
        PropertyBuilder property, ValueConverter<T, TValue> inner, ValueComparer<T> comparer)
        where TUnique : Unique<T>
        where T : notnull
    {
        var converter = new UniqueConverter<TUnique, T, TValue>(inner, comparer);
        property.HasConversion(converter, converter.Comparer);
    }
}
