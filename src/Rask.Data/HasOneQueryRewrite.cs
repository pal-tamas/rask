using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     Reads a read face's <see cref="HasOne{TTarget}" /> or <see cref="BelongsToThrough{TTarget, TVia}" /> navigation in a
///     query as the navigations it stands for:
///     <c>Where(p =&gt; p.Tank!.Name == "T1")</c> is the link's join, and <c>Include(p =&gt; p.Tank)</c> loads the link and
///     its target.
/// </summary>
/// <remarks>
///     The navigation is a getter of the face, which EF Core maps no column or relationship for: the generator hands its
///     path over (<see cref="HasOnePaths" />) and this writes it in where the query names it — in a lambda, through another
///     navigation (<c>f.Pistol.Tank</c>), and in an <c>Include</c>/<c>ThenInclude</c> chain, which becomes the one
///     include path it loads.
/// </remarks>
internal sealed class HasOneQueryRewrite : ExpressionVisitor
{
    /// <summary>The one instance: it holds nothing.</summary>
    public static readonly HasOneQueryRewrite Instance = new();

    private static readonly MethodInfo IncludePath =
        ((MethodCallExpression)((Expression<Func<IQueryable<object>, IQueryable<object>>>)(q => q.Include(""))).Body)
        .Method.GetGenericMethodDefinition();

    private static readonly MethodInfo AnyOf =
        ((MethodCallExpression)((Expression<Func<IEnumerable<object>, bool>>)(rows => rows.Any(_ => true))).Body)
        .Method.GetGenericMethodDefinition();

    private HasOneQueryRewrite()
    {
    }

    /// <summary><paramref name="query" /> with each <c>HasOne</c> it reads written as its path; the same query when it reads none.</summary>
    public Expression Rewritten(Expression query) => HasOnePaths.Any ? Visit(query) : query;

    protected override Expression VisitMember(MemberExpression node)
    {
        if (node is { Expression: { } row, Member: PropertyInfo property } && HasOnePaths.Find(row.Type, property.Name) is ({ } read, _))
        {
            var path = new Rebind(read.Parameters[0], Visit(row)).Visit(read.Body);
            return path.Type == node.Type ? path : Expression.Convert(path, node.Type);
        }

        return base.VisitMember(node);
    }

    // `l.Mast.Id == id` asks for a row that has it: `l.Masts.Any(m => m.Id == id)`, which a database finds from the mast — where reading
    // the one mast of every lamp first, to compare it, goes through them all.
    // `l.Mast == id`, the face named by an id, is the same question, and `l.Mast != id` the opposite one.
    protected override Expression VisitBinary(BinaryExpression node)
    {
        if (node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual && Named(node.Left, node.Right) is { } named)
        {
            return node.NodeType is ExpressionType.Equal ? named : Expression.Not(named);
        }

        return (node.NodeType is ExpressionType.Equal
                   ? Among(node.Left, node.Right, (one, value) => Expression.MakeBinary(node.NodeType, one, value, node.IsLiftedToNull, node.Method))
                     ?? Among(node.Right, node.Left, (one, value) => Expression.MakeBinary(node.NodeType, value, one, node.IsLiftedToNull, node.Method))
                   : null)
               ?? base.VisitBinary(node);
    }

    // `l.Mast == id`: the id of the one row, compared with it.
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = "The Id of a read face, which its own comparison with an id reads.")]
    private MethodCallExpression? Named(
        Expression hasOne, Expression id) =>
        hasOne is MemberExpression { Member: PropertyInfo property } && property.PropertyType.GetProperty("Id") is { } key && key.PropertyType == id.Type
            ? Among(Expression.Property(hasOne, key), id, Expression.Equal)
            : null;

    // Null for anything but a member of a HasOne beside a value that is never null, which a row that is not there never equals.
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Enumerable.Any closed over a read face, a class.")]
    [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "Enumerable.Any carries no trimming annotation on its element.")]
    private MethodCallExpression? Among(Expression compared, Expression value, Func<Expression, Expression, Expression> same)
    {
        if (!value.Type.IsValueType || Nullable.GetUnderlyingType(value.Type) is not null ||
            compared is not MemberExpression { Expression: MemberExpression { Expression: { } row, Member: PropertyInfo hasOne } } of ||
            HasOnePaths.Find(row.Type, hasOne.Name) is not ({ Body: MethodCallExpression { Arguments: [MemberExpression rows] } } read, _))
        {
            return null;
        }

        var one = Expression.Parameter(hasOne.PropertyType, "one");
        return Expression.Call(
            AnyOf.MakeGenericMethod(one.Type),
            new Rebind(read.Parameters[0], Visit(row)).Visit(rows),
            Expression.Lambda(same(of.Update(one), Visit(value)), one));
    }

    // Include(p => p.Tank).ThenInclude(t => t.Owner): one include of the path "TankPistols.Tank.Owner".
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Include(string) closed over the query's own row type.")]
    [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "Include(string) carries no trimming annotation on its row.")]
    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (IsInclude(node) && Chain(node) is ({ } source, { } path, true))
        {
            var row = source.Type.GetGenericArguments()[0];
            return Expression.Call(IncludePath.MakeGenericMethod(row), Visit(source), Expression.Constant(path));
        }

        return base.VisitMethodCall(node);
    }

    private static bool IsInclude(MethodCallExpression node) =>
        node.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions) &&
        node.Method.Name is nameof(EntityFrameworkQueryableExtensions.Include) or nameof(EntityFrameworkQueryableExtensions.ThenInclude) &&
        node.Arguments is [_, UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression }];

    // The query the chain starts from, its path, and whether a HasOne is on it — or null for one this cannot read as a path
    // (a filtered include), which is left as written.
    private static (Expression Source, string Path, bool ReadsHasOne)? Chain(MethodCallExpression node)
    {
        var steps = new List<string>();
        var hasOne = false;
        Expression current = node;

        while (current is MethodCallExpression call && IsInclude(call))
        {
            var lambda = (LambdaExpression)((UnaryExpression)call.Arguments[1]).Operand;
            if (Members(lambda.Body, lambda.Parameters[0], ref hasOne) is not { } members)
            {
                return null;
            }

            steps.InsertRange(0, members);
            current = call.Arguments[0];
            if (string.Equals(call.Method.Name, nameof(EntityFrameworkQueryableExtensions.Include), StringComparison.Ordinal))
            {
                return (current, string.Join('.', steps), hasOne);
            }
        }

        return null;
    }

    // `p.Pistol.Tank` as its include path, a HasOne written as the navigations it stands for.
    private static List<string>? Members(Expression body, ParameterExpression row, ref bool hasOne)
    {
        var names = new List<string>();
        while (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.TypeAs } cast)
        {
            body = cast.Operand;
        }

        for (; body is MemberExpression { Expression: { } owner, Member: PropertyInfo property }; body = owner)
        {
            if (HasOnePaths.Find(owner.Type, property.Name) is (_, { } include))
            {
                hasOne = true;
                names.Insert(0, include);
            }
            else
            {
                names.Insert(0, property.Name);
            }
        }

        return body == row && names.Count > 0 ? names : null;
    }

    private sealed class Rebind(ParameterExpression from, Expression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }
}
