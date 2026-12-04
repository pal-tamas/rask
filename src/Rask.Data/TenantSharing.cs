using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     The sharing table of an <see cref="ISharedBy{TTenant}" /> aggregate — <c>ProductSharing (TenantId, ProductId)</c>, a
///     row for each tenant that uses each row — and the filter that reads the aggregate through it.
/// </summary>
/// <remarks>
///     <para>
///         The table is a shared-type entity of the model (a property bag, named <c>{Aggregate}Sharing</c>), so migrations
///         make it and the filter can ask it, while no code of the app maps, reads or writes it. Its table and columns are
///         named by the app's rule as every other table's are — Rask's own: <c>product_sharings (tenant_id, product_id)</c>.
///         Its key is both columns, the tenant's first; its <c>ProductId</c> is a foreign key to the aggregate that cascades —
///         deleting the shared row deletes the uses no row of a tenant backs, while a tenant's own row naming it still
///         refuses the delete with its own foreign key — and its <c>TenantId</c> refers to the tenant's key as every tenant
///         table's does (<see cref="TenantReference" />), never cascading.
///     </para>
///     <para>
///         The filter is <c>unrestricted || EXISTS (sharing.ProductId = row.Id AND sharing.TenantId = @tenant)</c>, named as
///         the tenant filter is, so whatever lifts that one — <c>Tenant.Across()</c>, <c>X.Across(reason)</c> — lifts
///         this one. Unlike a tenant's table, a shared one with no tenant in flight is read whole rather than refused; with a
///         resolver that named no tenant it reads empty, as a tenant's table does.
///     </para>
/// </remarks>
internal static class TenantSharing
{
    /// <summary>The suffix of a sharing table's name: <c>ProductSharing</c>.</summary>
    internal const string Suffix = "Sharing";

    /// <summary>The name of the filter that reads a sharing table's per-tenant values as the tenant in flight's.</summary>
    internal const string ValuesFilter = "TenantValues";

    // The sharing tables' entity names, each with the aggregate it shares.
    private static readonly ConcurrentDictionary<string, Type> Shared = new(StringComparer.Ordinal);

    private static readonly MethodInfo SetMethod =
        ((MethodCallExpression)((Expression<Func<DbContext, object>>)(c => c.Set<Dictionary<string, object>>(""))).Body).Method;

    private static readonly MethodInfo TypedSetMethod =
        ((MethodCallExpression)((Expression<Func<DbContext, object>>)(c => c.Set<object>())).Body).Method.GetGenericMethodDefinition();

    private static readonly MethodInfo AnyMethod =
        ((MethodCallExpression)((Expression<Func<IQueryable<Dictionary<string, object>>, bool>>)(q => q.Any(x => x != null))).Body)
        .Method;

    private static readonly MethodInfo MarkerReader =
        Call((Expression<Func<ITenantScoped, int?>>)(scope => Marker(scope)));

    private static readonly MethodInfo AsParameter =
        Call((Expression<Func<int?, int?>>)(marker => EF.Parameter(marker)));

    private static readonly MethodInfo GuidReader =
        Call((Expression<Func<ITenantScoped, string, Guid?>>)((scope, table) => CurrentGuid(scope, table)));

    private static readonly MethodInfo Int32Reader =
        Call((Expression<Func<ITenantScoped, string, int?>>)((scope, table) => CurrentInt32(scope, table)));

    private static readonly MethodInfo Int64Reader =
        Call((Expression<Func<ITenantScoped, string, long?>>)((scope, table) => CurrentInt64(scope, table)));

    /// <summary>
    ///     The name of <paramref name="aggregate" />'s sharing entity type, <c>ProductSharing</c>, which the app's table rule
    ///     names the table after: <c>product_sharings</c> by Rask's own.
    /// </summary>
    internal static string NameOf(Type aggregate) => aggregate.Name + Suffix;

    /// <summary>The column of the shared row's key in its sharing table: <c>ProductId</c>.</summary>
    internal static string KeyOf(Type aggregate) => aggregate.Name + "Id";

    /// <summary>The aggregate <paramref name="entityType" /> is the sharing table of, or null when it is none.</summary>
    internal static Type? AggregateOf(IReadOnlyEntityType entityType) =>
        entityType.HasSharedClrType && Shared.TryGetValue(entityType.Name, out var aggregate) ? aggregate : null;

    /// <summary>
    ///     Maps the sharing table of every <see cref="ISharedBy{TTenant}" /> aggregate of the model, and filters the aggregate
    ///     through it.
    /// </summary>
    /// <exception cref="InvalidOperationException">A shared aggregate's context cannot supply the tenant.</exception>
    internal static void Map(ModelBuilder modelBuilder, List<IMutableEntityType> entityTypes, DbContext? context)
    {
        foreach (var entityType in entityTypes)
        {
            if (!ConventionRegistry.IsShared(entityType.ClrType) || entityType.BaseType is not null)
            {
                continue;
            }

            if (context is not ITenantScoped)
            {
                throw new InvalidOperationException(
                    $"'{entityType.ClrType.Name}' is shared by the tenants, but its DbContext " +
                    $"('{context?.GetType().Name ?? "none"}') cannot supply the current tenant. Declare the context as " +
                    "': DbContext, ITenantScoped' and call modelBuilder.ApplyRaskConventions(this).");
            }

            var aggregate = entityType.ClrType;
            var key = KeyProperty(entityType);
            var sharing = MapTable(modelBuilder, aggregate, key.ClrType, TenantValueOf(aggregate));
            sharing.HasAnnotation(SharingBackfill.Annotation, entityType.Name);

            // A use is no reference of its own: the shared row's delete takes its uses along, in its own statement. What still
            // refuses it is a tenant's row that names it, through that row's own foreign key and sentence.
            sharing.HasOne(aggregate).WithMany().HasForeignKey(KeyOf(aggregate)).OnDelete(DeleteBehavior.Cascade);
            RelateValues(modelBuilder, sharing, aggregate, context);

            modelBuilder.Entity(aggregate).HasQueryFilter(
                ModelBuilderExtensions.TenantFilter,
                BuildFilter(aggregate, key, sharing.Metadata, context));
        }
    }

    /// <summary>
    ///     Maps the sharing table on a read model as <paramref name="writeModel" /> mapped it, and filters the read face of
    ///     each shared aggregate through it.
    /// </summary>
    internal static void MapFaces(
        ModelBuilder modelBuilder, IEnumerable<ReadEntityMapping> mappings, IModel? writeModel, DbContext? context)
    {
        foreach (var mapping in mappings)
        {
            if (!ConventionRegistry.IsShared(mapping.WriteType))
            {
                continue;
            }

            if (context is not ITenantScoped)
            {
                throw new InvalidOperationException(
                    $"'{mapping.WriteType.Name}' is shared by the tenants, but the read context " +
                    $"('{context?.GetType().Name ?? "none"}') cannot supply the current tenant. It must be declared " +
                    "': DbContext, ITenantScoped'.");
            }

            var face = modelBuilder.Entity(mapping.ReadType).Metadata;
            var key = KeyProperty(face);
            var written = writeModel?.FindEntityType(NameOf(mapping.WriteType));

            // A face that reads tenant values reads the sharing table through their row, its one entity on the table.
            if (mapping.TenantValues is { } values && TenantValues.Of(mapping.WriteType).Count > 0)
            {
                var row = ReadTenantValueRows.Map(modelBuilder, mapping, values, key, written, TenantValueOf(mapping.WriteType));
                row.HasQueryFilter(ValuesFilter, BuildValuesFilter(mapping.WriteType, row.Metadata, context));
                modelBuilder.Entity(mapping.ReadType).HasQueryFilter(
                    ModelBuilderExtensions.TenantFilter,
                    BuildFilter(mapping.ReadType, key, row.Metadata, context));
                continue;
            }

            var sharing = MapTable(modelBuilder, mapping.WriteType, key.ClrType, TenantValueOf(mapping.WriteType));

            if (written is not null)
            {
                Mirror(sharing, written);
            }

            modelBuilder.Entity(mapping.ReadType).HasQueryFilter(
                ModelBuilderExtensions.TenantFilter,
                BuildFilter(mapping.ReadType, key, sharing.Metadata, context));
        }
    }

    /// <summary>
    ///     The type a sharing table keeps the tenant in: the value of the tenant's key — a <see cref="Guid" />, an
    ///     <see cref="int" /> or a <see cref="long" />, the value a typed id holds — and a <see cref="Guid" /> for a tenant
    ///     keyed by text.
    /// </summary>
    /// <exception cref="InvalidOperationException">The tenant is keyed by something no tenant is kept in.</exception>
    internal static Type TenantValueOf(Type aggregate)
    {
        var tenant = ConventionRegistry.SharerOf(aggregate)!;
        var key = KeyTypeOf(tenant);

        if (key == typeof(Guid) || key == typeof(int) || key == typeof(long))
        {
            return key;
        }

        if (key == typeof(string))
        {
            return typeof(Guid);
        }

        return key is not null && TenantColumn.TypedFor(key) is { } typed
            ? Nullable.GetUnderlyingType(typed.Value) ?? typed.Value
            : throw new InvalidOperationException(
                $"'{aggregate.Name}' is shared by '{tenant.Name}', which is keyed by '{key?.Name ?? "nothing"}'. A tenant is " +
                "keyed by a Guid, an int, a long, a string holding a Guid, or a typed id over one of them once it says ITenant.");
    }

    /// <summary>Whether the tenant <paramref name="aggregate" /> is shared by keeps its key as text, so nothing can refer to it.</summary>
    internal static bool TenantKeyedByText(Type aggregate) =>
        ConventionRegistry.SharerOf(aggregate) is { } tenant && KeyTypeOf(tenant) == typeof(string);

    // The key Entity<TKey> gives the tenant aggregate, or null.
    private static Type? KeyTypeOf(Type tenant)
    {
        for (var type = tenant; type is not null; type = type.BaseType)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Entity<>))
            {
                return type.GetGenericArguments()[0];
            }
        }

        return null;
    }

    private static IMutableProperty KeyProperty(IMutableEntityType entityType) =>
        entityType.FindPrimaryKey()?.Properties is [var only]
            ? only
            : throw new InvalidOperationException(
                $"'{entityType.ClrType.Name}' is shared by the tenants, which a key of one column is needed for: its " +
                "sharing table names a row by it.");

    [UnconditionalSuppressMessage("Trimming", "IL2067",
        Justification = "The columns are a tenant's key value (a Guid, an int, a long) and a mapped aggregate's own key type, " +
                        "which the model maps already.")]
    [UnconditionalSuppressMessage("Trimming", "IL2072",
        Justification = "A PerTenant's column is a mapped aggregate's key type, which the model maps already.")]
    private static EntityTypeBuilder<Dictionary<string, object>> MapTable(ModelBuilder modelBuilder, Type aggregate, Type key, Type tenant)
    {
        var name = NameOf(aggregate);
        Shared[name] = aggregate;

        var sharing = modelBuilder.SharedTypeEntity<Dictionary<string, object>>(name);
        sharing.IndexerProperty(tenant, Columns.TenantId).IsRequired();
        sharing.IndexerProperty(Nullable.GetUnderlyingType(key) ?? key, KeyOf(aggregate)).IsRequired();
        sharing.HasKey(Columns.TenantId, KeyOf(aggregate));

        // Named as a convention names it, so the app's table rule names it as every other table: product_sharings.
        ((IConventionEntityType)sharing.Metadata).Builder.ToTable(name);

        // Each tenant's own value of a PerTenant: a nullable column of the referenced aggregate's key.
        foreach (var declaration in TenantValues.Of(aggregate))
        {
            sharing.IndexerProperty(declaration.Key, declaration.KeyName);
        }

        return sharing;
    }

    // A PerTenant's column names a row of the aggregate it refers to, never cascading — and the sharing rows read
    // as values are the tenant in flight's only: none with no tenant, none across them.
    [UnconditionalSuppressMessage("Trimming", "IL2072",
        Justification = "The aggregate a PerTenant names is an entity type the model maps already.")]
    private static void RelateValues(ModelBuilder modelBuilder, EntityTypeBuilder<Dictionary<string, object>> sharing, Type aggregate, DbContext context)
    {
        var declarations = TenantValues.Of(aggregate);
        if (declarations.Count == 0)
        {
            return;
        }

        foreach (var declaration in declarations.Where(d => modelBuilder.Model.FindEntityType(d.Aggregate) is not null))
        {
            sharing.HasOne(declaration.Aggregate).WithMany().HasForeignKey(declaration.KeyName).OnDelete(DeleteBehavior.NoAction);
        }

        ((EntityTypeBuilder)sharing).HasQueryFilter(ValuesFilter, BuildValuesFilter(aggregate, sharing.Metadata, context));
    }

    /// <summary>The filter that reads a sharing table's per-tenant values as the tenant in flight's: <c>TenantId = @tenant</c>.</summary>
    internal static LambdaExpression BuildValuesFilter(Type aggregate, IReadOnlyEntityType sharing, DbContext context)
    {
        var shared = Expression.Parameter(sharing.ClrType, "sharing");
        var scope = Expression.Convert(Expression.Constant(context), typeof(ITenantScoped));
        var tenantColumn = sharing.FindProperty(Columns.TenantId)!;
        var current = Expression.Call(ReaderFor(tenantColumn.ClrType), scope, Expression.Constant(aggregate.Name));
        return Expression.Lambda(
            Expression.Equal(Expression.Convert(StoredProperty.Of(shared, tenantColumn), current.Type), current), shared);
    }

    // The read model's sharing table is the write model's: its table, schema and column names.
    internal static void Mirror(EntityTypeBuilder sharing, IEntityType written)
    {
        sharing.ToTable(written.GetTableName()!, written.GetSchema());
        var store = StoreObjectIdentifier.Create(written, StoreObjectType.Table);

        if (store is not { } table)
        {
            return;
        }

        foreach (var (property, column) in written.GetProperties().Select(p => (p.Name, p.GetColumnName(table))))
        {
            sharing.Property(property).HasColumnName(column);
        }
    }

    // Every row when unrestricted, else the rows the sharing table holds for the tenant in flight: an EXISTS on its key.
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "Set<T>() and Any<T>() over a tenant-value row the read model maps, which the model already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a mapped entity type, always a reference type.")]
    private static LambdaExpression BuildFilter(Type clrType, IReadOnlyProperty key, IReadOnlyEntityType sharing, DbContext context)
    {
        var row = Expression.Parameter(clrType, "row");
        var shared = Expression.Parameter(sharing.ClrType, "sharing");
        var scope = Expression.Convert(Expression.Constant(context), typeof(ITenantScoped));
        var table = Expression.Constant(clrType.Name);

        var sharedKey = sharing.FindProperty(KeyOf(AggregateOf(sharing) ?? ReadTenantValueRows.AggregateOf(sharing)!))!;
        var tenantColumn = sharing.FindProperty(Columns.TenantId)!;

        var sameRow = Same(StoredProperty.Of(shared, sharedKey), StoredProperty.Of(row, key));
        var current = Expression.Call(ReaderFor(tenantColumn.ClrType), scope, table);
        var sameTenant = Expression.Equal(Expression.Convert(StoredProperty.Of(shared, tenantColumn), current.Type), current);

        // The property bag by its name; a tenant-value row of the read model by its own type.
        var rows = sharing.HasSharedClrType
            ? Expression.Call(Expression.Constant(context), SetMethod, Expression.Constant(sharing.Name))
            : Expression.Call(Expression.Constant(context), TypedSetMethod.MakeGenericMethod(sharing.ClrType));
        var any = sharing.HasSharedClrType ? AnyMethod : AnyMethod.GetGenericMethodDefinition().MakeGenericMethod(sharing.ClrType);
        var used = Expression.Call(any, rows, Expression.Lambda(Expression.AndAlso(sameRow, sameTenant), shared));

        var unrestricted = Expression.Equal(
            Expression.Call(AsParameter, Expression.Call(MarkerReader, scope)),
            Expression.Constant(null, typeof(int?)));

        return Expression.Lambda(Expression.OrElse(unrestricted, used), row);
    }

    // The shared row's key is never null; the row's own may be read as its nullable type.
    private static BinaryExpression Same(Expression shared, Expression row) =>
        shared.Type == row.Type
            ? Expression.Equal(shared, row)
            : Expression.Equal(Expression.Convert(shared, row.Type), row);

    private static MethodInfo ReaderFor(Type tenant)
    {
        if (tenant == typeof(int))
        {
            return Int32Reader;
        }

        return tenant == typeof(long) ? Int64Reader : GuidReader;
    }

    /// <summary>
    ///     NULL when every shared row is read — inside <c>Tenant.Across()</c>, or with no tenant at all and no resolver
    ///     that named none — and 1 when one tenant's are: the filter asks <c>@marker IS NULL</c>, which EF Core folds away.
    /// </summary>
    internal static int? Marker(ITenantScoped scope)
    {
        _ = scope;
        return TenantInFlight.IsAcrossTenants || (TenantInFlight.Key is null && !TenantInFlight.IsUnresolved) ? null : 1;
    }

    /// <summary>
    ///     The tenant in flight, or null — for none, and for a resolver that named none, which then matches no sharing
    ///     row. Never throws for a missing tenant: a shared table is read with none.
    /// </summary>
    internal static Guid? InFlight() =>
        !TenantInFlight.IsAcrossTenants && TenantInFlight.Key is { } tenant && tenant != TenantInFlight.Nobody ? tenant : null;

    internal static Guid? CurrentGuid(ITenantScoped scope, string table)
    {
        _ = scope;
        _ = table;
        return InFlight();
    }

    internal static int? CurrentInt32(ITenantScoped scope, string table)
    {
        _ = scope;
        return InFlight() is { } tenant ? TenantColumn.Int32(tenant, table) : null;
    }

    internal static long? CurrentInt64(ITenantScoped scope, string table)
    {
        _ = scope;
        return InFlight() is { } tenant ? TenantColumn.Int64(tenant, table) : null;
    }

    /// <summary><paramref name="tenant" /> as the value a sharing table of <paramref name="aggregate" /> keeps.</summary>
    internal static object ValueFor(Guid tenant, Type aggregate)
    {
        var column = TenantValueOf(aggregate);
        if (column == typeof(int))
        {
            return TenantColumn.Int32(tenant, aggregate.Name);
        }

        return column == typeof(long) ? TenantColumn.Int64(tenant, aggregate.Name) : tenant;
    }

    private static MethodInfo Call(LambdaExpression lambda) => ((MethodCallExpression)lambda.Body).Method;
}
