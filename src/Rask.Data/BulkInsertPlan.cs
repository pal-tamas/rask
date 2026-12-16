using System.Collections.Concurrent;
using System.Data;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
/// The prepared <c>INSERT</c> for one entity type: the statement text, and for each mapped column the
/// accessor that reads it off an entity plus the conversion the provider expects. Built once per
/// (model, entity type) and reused — building it is reflection, and the point of the path it serves is to
/// hoist every per-row cost that can be hoisted.
/// </summary>
internal sealed class BulkInsertPlan
{
    // Keyed by the model, so a context configured differently gets its own plan and a collected model takes
    // its entry with it. Models are singletons per configuration, so this stays tiny.
    private static readonly ConditionalWeakTable<IModel, ConcurrentDictionary<Type, BulkInsertPlan>> Cache = new();

    private readonly ISqlGenerationHelper _sql;
    private readonly string _insertPrefix;
    private readonly ConcurrentDictionary<int, string> _packed = new();

    private BulkInsertPlan(
        ISqlGenerationHelper sql,
        string insertPrefix,
        IReadOnlyList<BulkInsertColumn> columns,
        BulkTimestamps? timestamps,
        BulkTenant? tenant)
    {
        _sql = sql;
        _insertPrefix = insertPrefix;
        CommandText = insertPrefix + "(" + string.Join(", ", columns.Select(static c => c.ParameterPlaceholder)) + ");";
        Columns = columns;
        Timestamps = timestamps;
        Tenant = tenant;
    }

    /// <summary>The single-row <c>INSERT</c>, with one named parameter per column.</summary>
    internal string CommandText { get; }

    /// <summary>
    /// The <c>INSERT … VALUES (…),(…)</c> for <paramref name="rows"/> rows, whose parameters are named by
    /// <see cref="PackedParameterName"/> in row-major order. Built once per row count: a load uses at most two —
    /// the full packing and its remainder.
    /// </summary>
    internal string PackedCommandText(int rows) =>
        _packed.GetOrAdd(rows, static (count, plan) => plan.BuildPacked(count), this);

    /// <summary>The name parameter <paramref name="index"/> (<c>row × columns + column</c>) is bound under.</summary>
    internal string PackedParameterName(int index) => _sql.GenerateParameterName(PackedParameter(index));

    private static string PackedParameter(int index) => "p" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private string BuildPacked(int rows)
    {
        var text = new System.Text.StringBuilder(_insertPrefix, _insertPrefix.Length + (rows * Columns.Count * 8));
        var index = 0;
        for (var r = 0; r < rows; r++)
        {
            text.Append(r == 0 ? "(" : ", (");
            for (var c = 0; c < Columns.Count; c++)
            {
                if (c > 0)
                {
                    text.Append(", ");
                }

                text.Append(_sql.GenerateParameterNamePlaceholder(PackedParameter(index++)));
            }

            text.Append(')');
        }

        return text.Append(';').ToString();
    }

    /// <summary>The mapped columns, in the order their parameters appear.</summary>
    internal IReadOnlyList<BulkInsertColumn> Columns { get; }

    /// <summary>Setters for the audit stamps, when the entity is <see cref="Entity{TId}"/>.</summary>
    internal BulkTimestamps? Timestamps { get; }

    /// <summary>The tenant column the writer stamps and checks, when the table is per tenant.</summary>
    internal BulkTenant? Tenant { get; }

    internal static BulkInsertPlan For<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(DbContext context)
        where TEntity : class
    {
        var perModel = Cache.GetValue(context.Model, static _ => new ConcurrentDictionary<Type, BulkInsertPlan>());
        return perModel.GetOrAdd(typeof(TEntity), _ => Build<TEntity>(context));
    }

    // An inheritance hierarchy or a navigation would need a graph walk and a discriminator this writer does not do.
    private static void EnsureFlat(IEntityType entityType)
    {
        var name = entityType.ClrType.Name;
        if (entityType.BaseType is not null || entityType.GetDirectlyDerivedTypes().Any())
        {
            throw Unsupported(
                $"{name} takes part in an inheritance hierarchy, whose discriminator and " +
                "shared table this writer does not build.");
        }

        if (entityType.GetNavigations().Any() || entityType.GetSkipNavigations().Any())
        {
            throw Unsupported(
                $"{name} has navigations, and nothing walks the graph on this path — related " +
                "rows would be silently dropped.");
        }
    }

    // Only values the STORE supplies are fatal — reading them back is exactly what the change tracker
    // is for. EF marks a Guid key ValueGenerated.OnAdd by convention even though the value is produced
    // on the client, and Rask entities set their own Id in a factory, so OnAdd alone must not
    // disqualify the most ordinary entity there is.
    private static void EnsureClientSupplied(IEntityType entityType, IProperty property)
    {
        var name = entityType.ClrType.Name;
        if (property.GetComputedColumnSql() is not null || property.GetDefaultValueSql() is not null)
        {
            throw Unsupported(
                $"{name}.{property.Name} is computed by the store, and reading generated " +
                "values back is exactly what the change tracker is for.");
        }

        if (property.ValueGenerated == ValueGenerated.OnAdd
            && property.IsPrimaryKey()
            && IsIntegral(property.ClrType))
        {
            throw Unsupported(
                $"{name}.{property.Name} is a store-assigned integer key, whose value only " +
                "exists after the insert the change tracker reads it back from.");
        }

        if (property.IsShadowProperty())
        {
            throw Unsupported(
                $"{name} has the shadow property '{property.Name}', which only the change " +
                "tracker can supply a value for.");
        }
    }

    // Nothing generates or assigns values on this path, so a key left at its default would be written
    // as-is - and the second such row would collide on the primary key. That covers a value-generated
    // property, and a Guid key the entity assigns itself: Rask.Data's key convention marks an Entity<TId>
    // key never generated, so a factory that forgot its Id would otherwise insert Guid.Empty here. Only a
    // Guid (or a strongly-typed id stored as one) is guarded that way - an enum or integer key whose
    // default is a real value must still insert.
    private static bool IsGuidKey(IProperty property, CoreTypeMapping mapping) =>
        property.IsPrimaryKey()
        && ((Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) == typeof(Guid)
            || mapping.Converter?.ProviderClrType == typeof(Guid));

    private static BulkInsertPlan Build<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(DbContext context)
        where TEntity : class
    {
        var entityType = context.Model.FindEntityType(typeof(TEntity))
            ?? throw Unsupported($"{typeof(TEntity).Name} is not mapped on this context.");

        if (StoreObjectIdentifier.Create(entityType, StoreObjectType.Table) is not { } storeObject)
        {
            throw Unsupported($"{typeof(TEntity).Name} does not map to a plain table.");
        }

        EnsureFlat(entityType);

        // The provider's own spelling of identifiers and parameters. A hand-written "…" works on SQLite,
        // PostgreSQL and SQL Server but is a string literal to MySQL, whose identifiers are backtick-quoted —
        // asking the provider is the only spelling right on all of them.
        var sql = context.GetService<ISqlGenerationHelper>();

        var columns = new List<BulkInsertColumn>();
        foreach (var property in entityType.GetProperties())
        {
            if (property.GetColumnName(storeObject) is not { } columnName)
            {
                continue;
            }

            EnsureClientSupplied(entityType, property);

            var mapping = property.GetTypeMapping();

            var parameter = $"p{columns.Count}";
            columns.Add(new BulkInsertColumn(
                columnName,
                sql.GenerateParameterName(parameter),
                sql.GenerateParameterNamePlaceholder(parameter),
                BuildGetter<TEntity>(property),
                // The parameters are bound here, not by the mapping: a Guid SQLite keeps as lower-case text is sent as that text.
                mapping is LowerGuidTypeMapping ? LowerGuidTypeMapping.Binding(mapping.Converter) : mapping.Converter,
                (mapping as RelationalTypeMapping)?.DbType,
                property.ValueGenerated != ValueGenerated.Never || IsGuidKey(property, mapping)
                    ? $"{typeof(TEntity).Name}.{property.Name}"
                    : null,
                GetDefault(property.ClrType)));
        }

        if (columns.Count == 0)
        {
            throw Unsupported($"{typeof(TEntity).Name} maps no columns.");
        }

        var table = sql.DelimitIdentifier(entityType.GetTableName()!, entityType.GetSchema());

        var prefix =
            $"INSERT INTO {table} (" +
            string.Join(", ", columns.Select(c => sql.DelimitIdentifier(c.ColumnName))) +
            ") VALUES ";

        return new BulkInsertPlan(sql, prefix, columns, BuildTimestamps<TEntity>(entityType), BuildTenant<TEntity>(entityType));
    }

    private static BulkTimestamps? BuildTimestamps<TEntity>(IEntityType entityType)
        where TEntity : class
    {
        if (!typeof(IEntity).IsAssignableFrom(typeof(TEntity)))
        {
            return null;
        }

        var createdAt = entityType.FindProperty(Rask.Data.Columns.CreatedAt);
        var updatedAt = entityType.FindProperty(Rask.Data.Columns.UpdatedAt);

        return createdAt is null || updatedAt is null
            ? null
            : new BulkTimestamps(BuildObjectSetter<TEntity>(createdAt), BuildObjectSetter<TEntity>(updatedAt), createdAt);
    }

    // The REGISTRY decides, as it does for the interceptor's stamp: a table that is not partitioned may keep a TenantId of
    // its own. A shadow column was refused with the other columns, so the property is on the type.
    private static BulkTenant? BuildTenant<TEntity>(IEntityType entityType)
        where TEntity : class
    {
        if (!ConventionRegistry.IsPerTenant(typeof(TEntity)) || entityType.FindProperty(Rask.Data.Columns.TenantId) is not { } property)
        {
            return null;
        }

        return new BulkTenant(BuildGetter<TEntity>(property), BuildObjectSetter<TEntity>(property), property, typeof(TEntity).Name);
    }

    // The framework owns CreatedAt/UpdatedAt, so their CLR setters are deliberately not public. EF exposes the
    // backing field it maps, which is the same door AuditingInterceptor goes through when it writes the entry.
    private static Action<object, object?> BuildObjectSetter<TEntity>(IProperty property)
        where TEntity : class
    {
        var entity = Expression.Parameter(typeof(object), "e");
        var value = Expression.Parameter(typeof(object), "v");
        var typed = Expression.Convert(entity, typeof(TEntity));

        var target = Writable(typed, property);

        // A get-only auto-property's backing field is readonly, which no expression assigns: it is set as EF Core sets it.
        if (target.Member is FieldInfo { IsInitOnly: true } readOnly)
        {
            return readOnly.SetValue;
        }

        return Expression.Lambda<Action<object, object?>>(
            Expression.Assign(target, Expression.Convert(value, property.ClrType)), entity, value).Compile();
    }

    // The member a setter writes: EF's backing field when it maps one, which reaches a setter that is not public — or,
    // for a get-only stamp EF holds without its field (`public Moment CreatedAt { get; }`), the compiler's backing field.
    private static MemberExpression Writable(Expression typed, IProperty property)
    {
        if (property.FieldInfo is { } field)
        {
            return Expression.Field(typed, field);
        }

        var info = property.PropertyInfo
                   ?? throw Unsupported($"{property.Name} has neither a backing field nor a property to write.");
        if (info.CanWrite)
        {
            return Expression.Property(typed, info);
        }

#pragma warning disable S3011 // the compiler's backing field of a get-only stamp is the one door there is
        var backing = property.DeclaringType.ClrType.GetField($"<{property.Name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
#pragma warning restore S3011
        return backing is not null
            ? Expression.Field(typed, backing)
            : throw Unsupported($"{property.Name} is read-only and has no backing field to write.");
    }

    private static Func<object, object?> BuildGetter<TEntity>(IProperty property)
        where TEntity : class
    {
        var entity = Expression.Parameter(typeof(object), "e");
        var typed = Expression.Convert(entity, typeof(TEntity));

        Expression read = property.PropertyInfo is { } info
            ? Expression.Property(typed, info)
            : Expression.Field(typed, property.FieldInfo
                ?? throw Unsupported($"{property.Name} has neither a property nor a backing field to read."));

        return Expression.Lambda<Func<object, object?>>(
            Expression.Convert(read, typeof(object)), entity).Compile();
    }

    private static bool IsIntegral(Type type) =>
        Type.GetTypeCode(Nullable.GetUnderlyingType(type) ?? type)
            is TypeCode.Byte or TypeCode.SByte or TypeCode.Int16 or TypeCode.UInt16
            or TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64 or TypeCode.UInt64;

    private static object? GetDefault([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type type) =>
        type.IsValueType && Nullable.GetUnderlyingType(type) is null ? Activator.CreateInstance(type) : null;

    internal static InvalidOperationException Unsupported(string reason) =>
        new($"BulkInsert cannot skip change tracking here: {reason} Drop SkipChangeTracking to insert " +
            "through the change tracker instead.");
}
