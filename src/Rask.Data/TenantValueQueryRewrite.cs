using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;

namespace Rask.Data;

/// <summary>
///     Reads a <see cref="BelongsToTenant{TAggregate}" /> in a query of its shared aggregate as the tenant in flight's value:
///     <c>Where(p =&gt; p.Category == categoryId)</c> and <c>p.Category != null</c> compare the <c>CategoryId</c> of the
///     product's sharing row for that tenant — a correlated read of one row, through the filter that reads the tenant's own.
/// </summary>
/// <remarks>
///     The value is no column of the aggregate's table, so it is compared where it is kept:
///     <c>(SELECT s.CategoryId FROM ProductSharing s WHERE s.ProductId = p.Id AND s.TenantId = @tenant) = @categoryId</c>.
///     With no tenant in flight, or across them, it reads none.
/// </remarks>
internal sealed class TenantValueQueryRewrite(IModel model) : ExpressionVisitor
{
    // Captured from real expressions, then opened to their definitions, so the trimmer can follow them.
    private static readonly MethodInfo WhereMethod =
        Definition((Expression<Func<IQueryable<object>, object>>)(q => q.Where(x => x != null)));

    private static readonly MethodInfo SelectMethod =
        Definition((Expression<Func<IQueryable<object>, object>>)(q => q.Select(x => x)));

    private static readonly MethodInfo FirstOrDefaultMethod =
        Definition((Expression<Func<IQueryable<object>, object?>>)(q => q.FirstOrDefault()));

    private static readonly MethodInfo EnumerableSelect =
        Definition((Expression<Func<IEnumerable<object>, object>>)(e => e.Select(x => x)));

    private static readonly MethodInfo EnumerableFirstOrDefault =
        Definition((Expression<Func<IEnumerable<object>, object?>>)(e => e.FirstOrDefault()));

    private static readonly MethodInfo IncludeByPath =
        Definition((Expression<Func<IQueryable<object>, object>>)(q => q.Include("")));

    /// <summary>
    ///     A read face's tenant value — <c>p.CategoryId</c>, <c>p.Category</c> — read off the tenant in flight's sharing row the
    ///     face holds: <c>p.__TenantValues.Select(v =&gt; v.CategoryId).FirstOrDefault()</c>.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "Enumerable's operators closed over a generated tenant-value row and a member's own type.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a mapped entity type and the type of one of its members.")]
    protected override Expression VisitMember(MemberExpression node)
    {
        if (node is { Expression: { } face, Member: PropertyInfo property } && FromLambda(face) &&
            FaceValue(face.Type, property.Name) is var (values, navigation, member))
        {
            var source = Expression.Property(Visit(face), navigation);
            var held = Expression.Parameter(values.RowType, "values");
            var read = Expression.Call(
                EnumerableSelect.MakeGenericMethod(values.RowType, member.PropertyType), source,
                Expression.Lambda(Expression.Property(held, member), held));
            return Expression.Call(EnumerableFirstOrDefault.MakeGenericMethod(member.PropertyType), read);
        }

        return base.VisitMember(node);
    }

    /// <summary>
    ///     <c>Include(p =&gt; p.Category)</c> — and any <c>ThenInclude</c> after it — on a face whose <c>Category</c> is a tenant
    ///     value's: the path through the sharing row the face holds, <c>Include("__TenantValues.Category")</c>.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "Include<T> closed over a mapped read face.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a mapped entity type, always a reference type.")]
    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (IncludePath(node) is var (source, path))
        {
            var entity = source.Type.GetGenericArguments()[0];
            return Expression.Call(IncludeByPath.MakeGenericMethod(entity), Visit(source), Expression.Constant(path));
        }

        return base.VisitMethodCall(node);
    }

    // The query below a chain of Include and ThenInclude whose Include is a tenant value's navigation, and the chain's path.
    private static (Expression Source, string Path)? IncludePath(MethodCallExpression node)
    {
        if (node.Method.DeclaringType != typeof(EntityFrameworkQueryableExtensions) || node.Arguments.Count != 2 ||
            Lambda(node.Arguments[1]) is not { } lambda || MemberPath(lambda) is not { } members)
        {
            return null;
        }

        if (string.Equals(node.Method.Name, nameof(EntityFrameworkQueryableExtensions.Include), StringComparison.Ordinal))
        {
            var face = lambda.Parameters[0].Type;
            return members is [var first, ..] && FaceNavigation(face, first) is { } values
                ? (node.Arguments[0], values.Navigation + "." + string.Join('.', members))
                : null;
        }

        return string.Equals(node.Method.Name, nameof(EntityFrameworkQueryableExtensions.ThenInclude), StringComparison.Ordinal) &&
               node.Arguments[0] is MethodCallExpression inner && IncludePath(inner) is var (source, path)
            ? (source, path + "." + string.Join('.', members))
            : null;
    }

    private static LambdaExpression? Lambda(Expression expression) =>
        expression switch
        {
            UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression quoted } => quoted,
            LambdaExpression lambda => lambda,
            _ => null,
        };

    // `p => p.Category.Owner`: Category, Owner; null for anything but members of the lambda's parameter.
    private static List<string>? MemberPath(LambdaExpression lambda)
    {
        var names = new List<string>();
        var current = Stripped(lambda.Body);
        while (current is MemberExpression { Expression: { } inner } member)
        {
            names.Insert(0, member.Member.Name);
            current = Stripped(inner);
        }

        return current == lambda.Parameters[0] && names.Count > 0 ? names : null;
    }

    // A member of a row the query reads — a lambda's parameter, or a member of one — never a value the query was handed.
    private static bool FromLambda(Expression expression)
    {
        var current = Stripped(expression);
        while (current is MemberExpression { Expression: { } inner })
        {
            current = Stripped(inner);
        }

        return current is ParameterExpression;
    }

    // The face's tenant values, its collection of the row, and the row's member `name` reads: CategoryId or Category.
    private static (ReadTenantValuesMapping Values, PropertyInfo Navigation, PropertyInfo Member)? FaceValue(Type face, string name)
    {
        if (ReadModelRegistry.IsEmpty || ReadModelRegistry.MappingOf(face) is not { TenantValues: { } values } mapping ||
            !TenantValues.Of(mapping.WriteType).Any(d =>
                string.Equals(d.KeyName, name, StringComparison.Ordinal) || string.Equals(d.Property, name, StringComparison.Ordinal)) ||
            mapping.ReadType.GetProperty(values.Navigation) is not { } navigation ||
            values.RowType.GetProperty(name) is not { } member)
        {
            return null;
        }

        return (values, navigation, member);
    }

    private static ReadTenantValuesMapping? FaceNavigation(Type face, string name) =>
        ReadModelRegistry.IsEmpty || ReadModelRegistry.MappingOf(face) is not { TenantValues: { } values } ||
        !values.References.Any(r => string.Equals(r.Navigation, name, StringComparison.Ordinal))
            ? null
            : values;

    protected override Expression VisitBinary(BinaryExpression node)
    {
        if (node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual &&
            (Compared(node.Left, node.Right) ?? Compared(node.Right, node.Left)) is var (value, id))
        {
            return node.NodeType == ExpressionType.Equal ? Expression.Equal(value, id) : Expression.NotEqual(value, id);
        }

        return base.VisitBinary(node);
    }

    // The tenant's value and the id it is compared with, both of the column's nullable type — or null when one side is no
    // BelongsToTenant of a row of the query, or the other no id.
    private (Expression Value, Expression Id)? Compared(Expression reference, Expression other)
    {
        if (Stripped(reference) is not MemberExpression { Expression: { } row, Member: PropertyInfo property } ||
            TenantValues.Find(row.Type, property.Name) is not { } declaration ||
            ValueOf(row, declaration) is not { } value)
        {
            return null;
        }

        var type = declaration.Key;
        var id = Stripped(other) switch
        {
            ConstantExpression { Value: null } or DefaultExpression => Expression.Constant(null, type),
            var e when e.Type == type || System.Nullable.GetUnderlyingType(type) == e.Type || Nullable(e.Type) == type => Lift(Visit(e), type),
            _ => null,
        };

        return id is null ? null : (value, id);
    }

    // sharing.Where(s => s.ProductId == row.Id).Select(s => s.CategoryId).FirstOrDefault(), over the sharing table's root.
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "Queryable's operators closed over the sharing table's property bag and a mapped column's type.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: Dictionary<string, object> and a key type the model already maps.")]
    private Expression? ValueOf(Expression row, TenantValueDeclaration declaration)
    {
        var aggregate = declaration.Entity;
        if (model.FindEntityType(TenantSharing.NameOf(aggregate)) is not { } sharing ||
            sharing.FindProperty(TenantSharing.KeyOf(aggregate)) is not { } sharedKey ||
            sharing.FindProperty(declaration.KeyName) is not { } column ||
            model.FindEntityType(aggregate)?.FindPrimaryKey()?.Properties is not [var key])
        {
            return null;
        }

        var bag = sharing.ClrType;
        var shared = Expression.Parameter(bag, "sharing");
        var ownKey = StoredProperty.Of(row, key);
        var sameRow = Expression.Equal(Lift(StoredProperty.Of(shared, sharedKey), Nullable(ownKey.Type)), Lift(ownKey, Nullable(ownKey.Type)));

        Expression rows = new EntityQueryRootExpression(sharing);
        rows = Expression.Call(WhereMethod.MakeGenericMethod(bag), rows, Expression.Quote(Expression.Lambda(sameRow, shared)));
        rows = Expression.Call(
            SelectMethod.MakeGenericMethod(bag, declaration.Key), rows,
            Expression.Quote(Expression.Lambda(Lift(StoredProperty.Of(shared, column), declaration.Key), shared)));
        return Expression.Call(FirstOrDefaultMethod.MakeGenericMethod(declaration.Key), rows);
    }

    private static Expression Stripped(Expression expression)
    {
        while (expression is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } convert)
        {
            expression = convert.Operand;
        }

        return expression;
    }

    private static Expression Lift(Expression expression, Type type) => expression.Type == type ? expression : Expression.Convert(expression, type);

    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "Nullable<T> over a key type of the model, a value type the model already holds.")]
    private static Type Nullable(Type type) =>
        type.IsValueType && System.Nullable.GetUnderlyingType(type) is null ? typeof(Nullable<>).MakeGenericType(type) : type;

    private static MethodInfo Definition(LambdaExpression lambda) =>
        ((MethodCallExpression)lambda.Body).Method.GetGenericMethodDefinition();
}
