using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     Writes what a property's initializer and <c>StoredDefault(…)</c> declared as the provider's own default SQL — a literal, the
///     database's clock in UTC, or its wall clock — and forgets the declaration.
/// </summary>
/// <remarks>
///     Every default is SQL (<c>HasDefaultValueSql</c>), never EF Core's <c>HasDefaultValue</c>: the model a migration is
///     made from then says exactly what a hand-written <c>HasDefaultValueSql("1000")</c> said, so moving to
///     <c>Size = 1000</c> changes no column.
/// </remarks>
/// <param name="sql">The provider's dialect, or null for a provider that writes no SQL.</param>
internal sealed class DatabaseDefaultConvention(ModelSql? sql) : IModelFinalizingConvention
{
    /// <summary>The provider-neutral declaration, a <see cref="DeclaredDefault" />.</summary>
    internal const string Annotation = "Rask:Default";

    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        // Every initializer first: one on a base's property is the base's column, finalized with the base below.
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            Initialized(entityType);
        }

        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            foreach (var property in entityType.GetDeclaredProperties())
            {
                if (property.FindAnnotation(Annotation)?.Value is not DeclaredDefault declared)
                {
                    continue;
                }

                property.RemoveAnnotation(Annotation);
                if (sql is not null)
                {
                    property.SetDefaultValueSql(Sql(property, declared, sql), fromDataAnnotation: true);
                }
            }
        }
    }

    // A property's initializer, as the generator registered it: its default unless Configure said one (StoredDefault, or
    // HasDefaultValueSql by hand), and always written by Rask.
    private static void Initialized(IConventionEntityType entityType)
    {
        foreach (var (name, initializer) in ConventionRegistry.DefaultsFor(entityType.ClrType))
        {
            if (entityType.FindProperty(name) is not { } property ||
                property.FindAnnotation(Annotation) is not null ||
                property.GetDefaultValueSqlConfigurationSource() is not null)
            {
                continue;
            }

            property.Builder.ValueGenerated(ValueGenerated.Never, fromDataAnnotation: true);
            var declared = initializer.Utc == true ? DeclaredDefault.NowUtc : DeclaredDefault.NowOffset;
            if (initializer.Value is { } make)
            {
                declared = new DeclaredDefault(DefaultKind.Value, Made(entityType, name, make));
            }

            property.SetAnnotation(Annotation, declared);
        }
    }

    private static object? Made(IConventionEntityType entityType, string name, Func<object?> make)
    {
        try
        {
            return make();
        }
        catch (Exception refused) when (refused is ArgumentException or InvalidOperationException or FormatException or OverflowException)
        {
            throw new InvalidOperationException(
                $"The initializer of {entityType.ClrType.Name}.{name} is its column's default, and it refused: {refused.Message} "
                + $"A default the value object refuses is written as the column stores it: b.StoredDefault(x => x.{name}, …).",
                refused);
        }
    }

    private static string Sql(IConventionProperty property, DeclaredDefault declared, ModelSql sql)
    {
        var mapping = sql.Mapping(property);
        var stored = Stored(property, mapping);
        var declaration = declared.Describe(property.Name);
        sql.Supported(declaration);

        switch (declared.Kind)
        {
            case DefaultKind.Value:
                return sql.Default(declared.Value, mapping, stored: false);

            case DefaultKind.Stored:
                var given = Nullable.GetUnderlyingType(declared.Value!.GetType()) ?? declared.Value.GetType();
                if (given != stored)
                {
                    throw new InvalidOperationException(
                        $"{declaration}: the column of {property.DeclaringType.DisplayName()}.{property.Name} stores a "
                        + $"{stored.Name}, and the default is a {given.Name}. Give the value as the column stores it.");
                }

                return sql.Default(declared.Value, mapping, stored: true);

            default:
                var clock = declared.Kind == DefaultKind.NowOffset ? typeof(DateTimeOffset) : typeof(DateTime);
                // SQLite holds a DateTimeOffset as its text (Rask.SQLite's converter, EF Core's own mapping): still the clock,
                // and the SQL writes the same text.
                var held = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
                var clockAsText = held == clock && stored == typeof(string) &&
                                  string.Equals(sql.Provider, ProviderNames.Sqlite, StringComparison.Ordinal);
                if (stored != clock && !clockAsText)
                {
                    throw new InvalidOperationException(
                        $"{declaration}: {property.DeclaringType.DisplayName()}.{property.Name} stores a {stored.Name}. "
                        + "A DateTimeOffset defaults to () => Clock.Now, a DateTime to () => Clock.Now.UtcDateTime.");
                }

                // A column that keeps the wall clock (StoredTimes.Local) defaults to the database's clock on that wall, in
                // the zone the model is built in.
                var wall = OneValueConverters.KeepsWallClock(property.GetValueConverter()) ? Rask.Clock.Zone : null;
                return sql.Now(clock, property.GetColumnType() ?? mapping?.StoreType, wall);
        }
    }

    // What the column holds: a value object's (or an enum's) converted type, the property's own otherwise.
    private static Type Stored(IConventionProperty property, RelationalTypeMapping? mapping)
    {
        var type = (property.GetValueConverter() ?? mapping?.Converter)?.ProviderClrType ?? property.ClrType;
        type = Nullable.GetUnderlyingType(type) ?? type;

        // An enum with no converter of its own is stored as its number, by the provider's built-in conversion.
        return type.IsEnum ? Enum.GetUnderlyingType(type) : type;
    }
}
