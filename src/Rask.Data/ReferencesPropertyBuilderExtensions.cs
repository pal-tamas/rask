using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     EF Core's column settings written over a <see cref="References{TTarget}" />, held as the column the reference is
///     stored in: <c>b.Property(c =&gt; c.AccountCurrency).HasDefaultValue(CurrencyIds.Huf)</c>.
/// </summary>
public static class ReferencesPropertyBuilderExtensions
{
    // EF Core's RelationalAnnotationNames.DefaultValue: what HasDefaultValue writes, moved onto the column as the model is
    // finalized (ReferencesRelationships), where the id is of the column's own type.
    private const string DefaultValue = "Relational:DefaultValue";

    /// <summary>
    ///     The value the database gives the reference's column when a new row leaves it unset: the id —
    ///     <c>HasDefaultValue(CurrencyIds.Huf)</c> — or a reference holding it.
    /// </summary>
    /// <typeparam name="TTarget">The aggregate, or the entity inside another, referred to.</typeparam>
    /// <param name="property">The reference's builder.</param>
    /// <param name="value">The id, a reference, or the row referred to.</param>
    /// <returns>The same builder.</returns>
    public static PropertyBuilder<References<TTarget>> HasDefaultValue<TTarget>(this PropertyBuilder<References<TTarget>> property, object? value)
        where TTarget : class, IEntity
    {
        ArgumentNullException.ThrowIfNull(property);
        Default(property.Metadata, value);
        return property;
    }

    /// <summary>
    ///     The value the database gives the optional reference's column when a new row leaves it unset: the id, or a
    ///     reference holding it.
    /// </summary>
    /// <typeparam name="TTarget">The aggregate, or the entity inside another, referred to.</typeparam>
    /// <param name="property">The reference's builder.</param>
    /// <param name="value">The id, a reference, or the row referred to.</param>
    /// <returns>The same builder.</returns>
    public static PropertyBuilder<References<TTarget>?> HasDefaultValue<TTarget>(this PropertyBuilder<References<TTarget>?> property, object? value)
        where TTarget : class, IEntity
    {
        ArgumentNullException.ThrowIfNull(property);
        Default(property.Metadata, value);
        return property;
    }

    // Set past EF Core's check of the value against the reference's own type: the column it moves onto is the id's.
    private static void Default(IMutableProperty property, object? value) =>
        property.SetAnnotation(DefaultValue, ReferencesKeys.AsStored(value is IKeyedEntity row ? row.Key : value));
}
