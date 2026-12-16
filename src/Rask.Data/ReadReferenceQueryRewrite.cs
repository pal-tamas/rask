using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     Reads a read face's navigation compared with an id — <c>Transaction.Where(t =&gt; t.Provider == providerId)</c>, the
///     same words as the aggregate's <c>References</c> — as the reference's own column, <c>t.ProviderId == providerId</c>.
/// </summary>
/// <remarks>
///     Every read face keyed by an id of a value type is generated with <c>==</c> and <c>!=</c> against that id, which no
///     database can call. Where the navigation is the dependent side of a one-column foreign key the comparison becomes
///     that column, with no join; any other navigation — a row reached through a link, or the row itself — compares its
///     <c>Id</c>, which EF Core reaches through the join. <c>== null</c> is the reference's own comparison, left alone.
/// </remarks>
internal sealed class ReadReferenceQueryRewrite(IReadOnlyModel? model) : ExpressionVisitor
{
    private const string Key = "Id";

    /// <summary><paramref name="query" /> with every navigation compared with an id read as a column.</summary>
    internal static Expression Rewrite(Expression query, IReadOnlyModel? model) => new ReadReferenceQueryRewrite(model).Visit(query);

    protected override Expression VisitBinary(BinaryExpression node)
    {
        if (node is { NodeType: ExpressionType.Equal or ExpressionType.NotEqual, Method: { IsStatic: true, DeclaringType: { } face } method } &&
            method.Name is "op_Equality" or "op_Inequality" &&
            typeof(IReadModel).IsAssignableFrom(face) &&
            (node.Left.Type == face ? (node.Left, node.Right) : (node.Right, node.Left)) is var (row, id) &&
            row.Type == face &&
            Column(Visit(row)) is { } key)
        {
            var (column, held) = Lifted(key, Visit(id));
            return node.NodeType == ExpressionType.Equal ? Expression.Equal(column, held) : Expression.NotEqual(column, held);
        }

        return base.VisitBinary(node);
    }

    // The reference's column where `row` is a navigation held by a one-column foreign key of the row it is on; else the
    // row's own Id, through whatever join reaches it.
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "A read face's mapped properties, which the read model roots.")]
    private MemberExpression? Column(Expression row)
    {
        if (row is MemberExpression { Expression: { } owner, Member: PropertyInfo navigation } &&
            model?.FindEntityType(owner.Type)?.FindNavigation(navigation.Name) is { IsOnDependent: true, ForeignKey.Properties: [{ PropertyInfo: { } foreignKey }] } &&
            foreignKey.DeclaringType?.IsAssignableFrom(owner.Type) == true)
        {
            return Expression.Property(owner, foreignKey);
        }

        return row.Type.GetProperty(Key) is { } id ? Expression.Property(row, id) : null;
    }

    // Both sides of the column's nullable type when either may hold none, so the id's own == compares them.
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "Nullable<T> over a key type of the model, a value type the model already holds.")]
    private static (Expression Column, Expression Id) Lifted(Expression column, Expression id)
    {
        if (column.Type == id.Type)
        {
            return (column, id);
        }

        var type = Nullable.GetUnderlyingType(column.Type) is null && column.Type.IsValueType
            ? typeof(Nullable<>).MakeGenericType(column.Type)
            : column.Type;
        return (column.Type == type ? column : Expression.Convert(column, type), id.Type == type ? id : Expression.Convert(id, type));
    }
}
