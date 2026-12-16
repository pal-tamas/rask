using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     A numbering a migration numbers whole (<see cref="NumberedMigration" />): every row of the table, by the rules a save
///     numbers it by, in one set-based statement.
/// </summary>
public sealed partial class Numbering<TEntity>
{
    string INumbering.Migration(DbContext context)
    {
        var entity = context.Model.FindEntityType(typeof(TEntity))!;
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        var sql = context.GetService<ISqlGenerationHelper>();
        var key = entity.FindPrimaryKey()!.Properties[0];
        var number = entity.FindProperty(NumberName)!;
        string Column(IProperty property) => sql.DelimitIdentifier(property.GetColumnName(table)!);

        return new NumberingSql(
            sql.DelimitIdentifier(table.Name, table.Schema),
            Column(key),
            Column(number),
            number.IsColumnNullable(table),
            [.. Partition(entity).Select(Column), Column(Mapped(entity, Within))],
            [.. Order.Select(o => Column(Mapped(entity, o))), Column(key)],
            SameAs is null ? null : Column(Mapped(entity, SameAs.Row)),
            Keys(context, key, counted: true),
            Keys(context, key, counted: false)).Statement(context.Database.ProviderName);
    }

    // A tenant's rows are numbered apart from another's, as a save numbers them under the tenant filter: a root keeps its
    // tenant in a column of its own, and a child's group lies within its parent anyway.
    private static IEnumerable<IProperty> Partition(IEntityType entity) =>
        TenantParents.IsPartitioned(typeof(TEntity)) && entity.FindAnnotation(TenantParents.Annotation) is null &&
        entity.FindProperty(Columns.TenantId) is { } tenant
            ? [tenant]
            : [];

    // The column a member of the rules reads: a migration numbers by columns.
    private IProperty Mapped(IEntityType entity, LambdaExpression member)
    {
        var body = member.Body is UnaryExpression { NodeType: ExpressionType.Convert } cast ? cast.Operand : member.Body;
        var name = body switch
        {
            MemberExpression { Expression: ParameterExpression } read => read.Member.Name,

            // A reference, read as its column (BelongsToColumns.AsColumn).
            MethodCallExpression { Arguments: [ParameterExpression, _] } call => BelongsToColumns.PropertyCalled(call),
            _ => null,
        };
        return name is not null && entity.FindProperty(name) is { } property
            ? property
            : throw new NotSupportedException(
                $"{Name} is numbered by its migration in SQL, which reads {member} from a column: name a mapped property of {typeof(TEntity).Name}.");
    }

    // The keys of the rows the numbering counts (in a group, not a part, not skipped) — or of every row a save sees — as
    // EF Core writes the query: every tenant's rows, the soft-deleted left out as a save leaves them out.
    private string Keys(DbContext context, IProperty key, bool counted)
    {
        var row = Expression.Parameter(typeof(TEntity), "row");
        var rows = context.Set<TEntity>().IgnoreQueryFilters([ModelBuilderExtensions.TenantFilter]);
        if (counted)
        {
            Expression condition = Expression.Not(Skipped(context, row));
            var within = NumberingOrder.Rebind.To(Within, row);
            if (!within.Type.IsValueType || Nullable.GetUnderlyingType(within.Type) is not null)
            {
                condition = Expression.AndAlso(Expression.NotEqual(within, Expression.Constant(null, within.Type)), condition);
            }

            if (Counted(row) is { } own)
            {
                condition = Expression.AndAlso(own, condition);
            }

            rows = Where(rows, row, NumberingRules.Inlined(condition));
        }

        // Without the tag the read guard marks a query that lifts the tenant filter with: this SQL runs in a migration.
        var query = UnfilteredReads.Untagged(
            rows.Select(Expression.Lambda<Func<TEntity, object>>(Expression.Convert(StoredProperty.Of(row, key), typeof(object)), row))
                .ToQueryString());
        return query.StartsWith("DECLARE ", StringComparison.Ordinal) || query.StartsWith(".param ", StringComparison.Ordinal) ||
               query.StartsWith("-- ", StringComparison.Ordinal)
            ? throw new NotSupportedException(
                $"{Name} is numbered by its migration in SQL, and its skip or SkipWhen reads a value EF Core sends as a parameter: compare with a constant.")
            : query;
    }
}
