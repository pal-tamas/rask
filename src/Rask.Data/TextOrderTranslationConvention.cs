using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <summary>
///     Gives every text column of a model the app's language's comparison — case aside, accents kept apart — on a
///     database that compares by a collation Rask provides, binary keys beside them, and teaches the model what the
///     obsolete <see cref="TextOrderExtensions.InTextOrder" /> is written as in SQL.
/// </summary>
/// <remarks>
///     <para>
///         SQLite has no such default, so where the provider registers the collation on each connection
///         (<see cref="ITextCollationEnforcer" />, which <c>UseRaskSqlite</c> adds) every text column is created with it:
///         equality, a unique index, <c>GROUP BY</c> and <c>ORDER BY</c> then compare in the language. PostgreSQL through
///         <c>UseRaskPostgres</c> does the same with a nondeterministic ICU collation its migrations create. On both a key
///         and a foreign key column is binary (<c>BINARY</c>, <c>"C"</c>), so an id compares byte for byte.
///     </para>
///     <para>
///         SQL Server is not this convention's: no column there is given a collation — the columns of a database made
///         before keep theirs — and <c>UseRaskSqlServer</c> writes the language's collation into each text
///         <c>ORDER BY</c> instead (and <c>InTextOrder()</c> itself). A plain <c>UseNpgsql</c> orders
///         <c>InTextOrder()</c> by the language's ICU collation and leaves the columns alone. Read once, as the model is
///         built.
///     </para>
/// </remarks>
internal sealed class TextOrderTranslationConvention : IModelInitializedConvention, IModelFinalizingConvention
{
    private readonly string? _orderedBy;
    private readonly string? _columns;
    private readonly string? _annotated;
    private readonly string? _keys;

    /// <summary>The convention, as <see cref="For" /> reads it off the provider.</summary>
    /// <param name="orderedBy">The collation <c>InTextOrder()</c> writes, or null to order by the column as it is.</param>
    /// <param name="columns">The collation every text column gets, or null to leave the columns as they are.</param>
    /// <param name="annotated">The language the model carries for the connections that register the collation, or null.</param>
    /// <param name="keys">The collation a text key or foreign key column gets instead of <paramref name="columns" />, or null.</param>
    private TextOrderTranslationConvention(string? orderedBy, string? columns, string? annotated, string? keys = null)
    {
        _orderedBy = orderedBy;
        _columns = columns;
        _annotated = annotated;
        _keys = keys;
    }

    /// <summary>The convention for the language <paramref name="culture" /> on the provider <paramref name="services" /> belong to.</summary>
    /// <exception cref="InvalidOperationException">The language is not one Rask orders alike on every database.</exception>
    internal static TextOrderTranslationConvention For(string culture, IServiceProvider services)
    {
        var collation = TextCollation.For(culture);
        var provider = services.GetService<IDatabaseProvider>()?.Name;
        if (Enforcer(services) is { } enforcer
            && (string.Equals(provider, ProviderNames.Postgres, StringComparison.Ordinal)
                || string.Equals(provider, ProviderNames.Sqlite, StringComparison.Ordinal)))
        {
            return new TextOrderTranslationConvention(enforcer.Collation, enforcer.Collation, collation.Culture.Name, enforcer.KeyCollation);
        }

        // A plain UseNpgsql: the language's ICU order where it is asked for, the columns as they are.
        return string.Equals(provider, ProviderNames.Postgres, StringComparison.Ordinal)
            ? new TextOrderTranslationConvention(collation.IcuCollation, columns: null, annotated: null)
            : new TextOrderTranslationConvention(orderedBy: null, columns: null, annotated: null);
    }

    private static ITextCollationEnforcer? Enforcer(IServiceProvider services) =>
        services.GetService<IDbContextOptions>()?.Extensions.OfType<ITextCollationEnforcer>().FirstOrDefault();

    public void ProcessModelInitialized(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        // The obsolete InTextOrder() still runs where an app has not taken it out yet (RASK200).
#pragma warning disable RASK200
        var function = modelBuilder.HasDbFunction(new Func<string, string>(TextOrderExtensions.InTextOrder).Method);
#pragma warning restore RASK200

        function?.HasTranslation(_orderedBy is { } name
            ? arguments => new CollateExpression(arguments[0], name)
            : static arguments => arguments[0]);

        if (_annotated is not null)
        {
            modelBuilder.HasAnnotation(TextCollation.Annotation, _annotated);
        }
    }

    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        if (_columns is null)
        {
            return;
        }

        var identifiers = TypedIds(modelBuilder.Metadata);
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes().Where(static e => !e.IsMappedToJson()))
        {
            Collate(entityType.GetDeclaredProperties(), entityType.GetDeclaredComplexProperties(), identifiers);
        }
    }

    // Identifiers compare binary, text in the app's language — decided by the column's TYPE, never its name. A column the
    // model gave a collation of its own keeps it; a JSON document's members are no columns at all.
    private void Collate(
        IEnumerable<IConventionProperty> properties, IEnumerable<IConventionComplexProperty> complexProperties, IReadOnlySet<Type> identifiers)
    {
        foreach (var property in properties.Where(static p => IsText(p) && p.GetCollation() is null))
        {
            property.Builder.UseCollation(_keys is not null && IsIdentifier(property, identifiers) ? _keys : _columns);
        }

        foreach (var type in complexProperties.Select(static c => c.ComplexType).Where(static t => !t.IsMappedToJson()))
        {
            Collate(type.GetDeclaredProperties(), type.GetDeclaredComplexProperties(), identifiers);
        }
    }

    // An identifier: a key (the row's own or an alternate one), a foreign key — a BelongsTo's column among them — the
    // tenant column Rask's tenant reference ties to the tenant's key outside EF Core's model, or a column of a typed id.
    private static bool IsIdentifier(IConventionProperty property, IReadOnlySet<Type> identifiers) =>
        property.IsKey()
        || property.IsForeignKey()
        || identifiers.Contains(Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType)
        || IsTenantColumn(property);

    // A root's, and the copy every child of a tenant-scoped aggregate keeps of it (ChildTenantColumn), compared alike.
    private static bool IsTenantColumn(IConventionProperty property) =>
        property.DeclaringType is IConventionEntityType entityType
        && (ConventionRegistry.TenantOf(entityType.ClrType) is not null || TenantParents.IsThroughParent(entityType))
        && string.Equals(property.Name, Columns.TenantId, StringComparison.Ordinal);

    // The typed ids: the types an entity of the model is keyed by that are none of the store's own (a string, a Guid, a
    // number), so a ProductId held anywhere — key, reference or a plain property — is an identifier wherever it is a column.
    private static HashSet<Type> TypedIds(IConventionModel model) =>
        [
            .. model.GetEntityTypes()
                .Select(static e => e.FindPrimaryKey()?.Properties is [var key] ? key.ClrType : null)
                .OfType<Type>()
                .Where(static t => !t.IsPrimitive && t != typeof(string) && t != typeof(Guid) && t != typeof(decimal)),
        ];

    private static bool IsText(IReadOnlyProperty property) =>
        (property.GetValueConverter()?.ProviderClrType ?? property.GetProviderClrType() ?? property.ClrType) == typeof(string);
}
