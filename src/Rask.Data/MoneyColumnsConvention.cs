using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     The columns money is stored in: a <see cref="Currency" /> is its ISO 4217 code, <c>char(3)</c>; a
///     <see cref="Country" /> its ISO 3166-1 alpha-2 code, <c>char(2)</c>; an amount (a <see cref="Money" />'s, a
///     <see cref="Pricing" />'s, a fixed-currency one's) <c>decimal(28, 9)</c> — enough for a total in forints and the
///     digits of a unit price, which money never rounds by itself.
/// </summary>
/// <remarks>
///     At convention strength: an attribute on the property or the app's <c>Configure</c> (<c>HasPrecision</c>,
///     <c>HasMaxLength</c>) has the last word.
/// </remarks>
internal sealed class MoneyColumnsConvention : IModelFinalizingConvention
{
    /// <summary>The precision of an amount column.</summary>
    internal const int Precision = 28;

    /// <summary>The scale of an amount column.</summary>
    internal const int Scale = 9;

    /// <summary>
    ///     Stores a currency and a country as their codes wherever they stand, and sizes the money columns. Both are
    ///     Rask.Core's, so an app's generated model never sees their state: the converters are named here.
    /// </summary>
    internal static void Add(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Currency>().HaveConversion<CurrencyCode>();
        configurationBuilder.Properties<Country>().HaveConversion<CountryCode>();
        configurationBuilder.Conventions.Add(static _ => new MoneyColumnsConvention());
    }

    // The two classes stored as a code, wherever they stand.
    internal static bool IsCode(Type type) => type == typeof(Currency) || type == typeof(Country);

    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        // DIAGNOSTIC (temporary): who still points at Money as a row?
        if (modelBuilder.Metadata.GetEntityTypes().FirstOrDefault(static e => e.ClrType == typeof(Money)) is { } row)
        {
            throw new InvalidOperationException("DIAG Money row " + row.GetConfigurationSource() + ": " + string.Join("; ",
                row.GetReferencingForeignKeys().Select(static k => k.DeclaringEntityType.DisplayName() + "." + k.DependentToPrincipal?.Name + "/" + k.PrincipalToDependent?.Name + " " + k.GetConfigurationSource())) +
                " | owned " + row.IsOwned() + " | " + string.Join(",", row.GetForeignKeys().Select(static k => k.PrincipalEntityType.DisplayName())));
        }

        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            Columns(entityType);
        }
    }

    private static void Columns(IConventionTypeBase type)
    {
        foreach (var property in type.GetDeclaredProperties())
        {
            Column(type, property);
        }

        foreach (var complex in type.GetDeclaredComplexProperties())
        {
            Columns(complex.ComplexType);
        }
    }

    private static void Column(IConventionTypeBase type, IConventionProperty property)
    {
        var held = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        if (held == typeof(Currency))
        {
            Code(property, 3);
        }
        else if (held == typeof(Country))
        {
            Code(property, 2);
        }
        else if (held == typeof(Money) || (held == typeof(decimal) && type.ClrType == typeof(Money)))
        {
            property.Builder.HasPrecision(Precision);
            property.Builder.HasScale(Scale);
        }
    }

    private static void Code(IConventionProperty property, int length)
    {
        property.Builder.HasMaxLength(length);
        property.Builder.IsFixedLength(true);
        property.Builder.IsUnicode(false);
    }

    private sealed class CurrencyCode() : ValueConverter<Currency, string>(static c => c.Code, static code => Currency.Of(code));

    private sealed class CountryCode() : ValueConverter<Country, string>(static c => c.Code, static code => Country.Of(code));
}
