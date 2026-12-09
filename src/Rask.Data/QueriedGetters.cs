using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;

namespace Rask.Data;

/// <summary>
///     Reads an expression-bodied getter in a query as its body: with <c>public bool Counts =&gt; MergedParentId == null
///     &amp;&amp; State == FuelingState.Normal;</c>, <c>Where(f =&gt; f.Counts)</c> is the two comparisons, <c>Parts.Sum(…)</c>
///     a correlated <c>SUM</c> and <c>Filings.Any(…)</c> an <c>EXISTS</c> — on the entity and on its read face, in a nested
///     lambda and through a navigation, and a getter reading another getter inlines both.
/// </summary>
/// <remarks>
///     <para>
///         The generator hands each body over as the assembly loads (<see cref="ConventionRegistry.DeclareGetter{TEntity, TValue}" />),
///         and RASK297 refuses, where the query is written, a getter whose body no query can hold. A getter is never a
///         column: EF Core maps no property without a setter or a field, so nothing is ignored by hand.
///     </para>
///     <para>
///         A getter of a value object made where it is read — <c>public Litres Total =&gt; new(Parts.Sum(p =&gt;
///         p.Litres.Value));</c> — is read as the value it is made of: <c>.Value</c> of it, a comparison with it and an order by
///         it are the number's, as they are for a value object's column.
///     </para>
/// </remarks>
internal static class QueriedGetters
{
    private static readonly ConcurrentDictionary<(Type Type, string Property), LambdaExpression> Declared = new();

    /// <summary>Records <paramref name="body" /> as what <paramref name="property" /> of <paramref name="type" /> reads as.</summary>
    internal static void Declare(Type type, string property, LambdaExpression body) => Declared[(type, property)] = body;

    /// <summary>Whether <paramref name="property" /> of <paramref name="type" /> is a getter a query reads as its body: no column.</summary>
    internal static bool IsGetter(Type type, string property) => !Declared.IsEmpty && Find(type, property) is not null;

    /// <summary><paramref name="query" /> with each getter it reads written as its body; the same query when it reads none.</summary>
    internal static Expression Inlined(Expression query) => Declared.IsEmpty ? query : new Inliner().Visit(query);

    /// <summary><paramref name="lambda" /> with each getter it reads written as its body; the same lambda when it reads none.</summary>
    internal static LambdaExpression Inlined(LambdaExpression lambda) => (LambdaExpression)Inlined((Expression)lambda);

    private static LambdaExpression? Find(Type? type, string property)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (Declared.TryGetValue((type, property), out var body))
            {
                return body;
            }
        }

        return null;
    }

    private sealed class Inliner : ExpressionVisitor
    {
        // A getter reading itself back is refused at compile time; this stops on one all the same.
        private readonly HashSet<LambdaExpression> _inlining = [];

        // The value objects a getter's body made, which alone are read as their value: one the query itself makes
        // (`f.Litres == new Litres(5)`) is left to EF Core, as it always was.
        private readonly HashSet<NewExpression> _made = [];

        protected override Expression VisitMember(MemberExpression node)
        {
            if (node is { Expression: { } row, Member: PropertyInfo property } &&
                Find(row.Type, property.Name) is { } body && _inlining.Add(body))
            {
                var inlined = Visit(NumberingOrder.Rebind.To(body, Visit(row)));
                _inlining.Remove(body);
                if (inlined is NewExpression { Arguments.Count: 1 } valueObject && typeof(Value).IsAssignableFrom(valueObject.Type))
                {
                    _made.Add(valueObject);
                }

                return Fit(inlined, node.Type);
            }

            // `new Litres(x).Value` is x.
            var visited = base.VisitMember(node);
            return visited is MemberExpression { Expression: { } made, Member.Name: nameof(Number.Value) } read && Made(made) is { } value
                ? Fit(value, read.Type)
                : visited;
        }

        // `new Litres(x) > limit` compares x with the number the limit holds.
        protected override Expression VisitBinary(BinaryExpression node)
        {
            var visited = base.VisitBinary(node);
            if (visited is not BinaryExpression
                {
                    NodeType: ExpressionType.Equal or ExpressionType.NotEqual or ExpressionType.LessThan or ExpressionType.LessThanOrEqual
                    or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual,
                } compared ||
                (Made(compared.Left) ?? Made(compared.Right)) is not { } value ||
                Held(compared.Left, value.Type) is not { } left || Held(compared.Right, value.Type) is not { } right)
            {
                return visited;
            }

            var lifted = Nullable.GetUnderlyingType(left.Type) is not null || Nullable.GetUnderlyingType(right.Type) is not null;
            return Expression.MakeBinary(compared.NodeType, Lift(left, lifted), Lift(right, lifted));
        }

        // `OrderBy(s => new Litres(x))` orders by x.
        [UnconditionalSuppressMessage("AOT", "IL3050",
            Justification = "The ordering method is closed over the row and a value a column holds, both of the model.")]
        [UnconditionalSuppressMessage("Trimming", "IL2060",
            Justification = "Queryable/Enumerable ordering methods carry no trimming annotations on their type parameters.")]
        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            var visited = base.VisitMethodCall(node);
            if (visited is not MethodCallExpression
                {
                    Method:
                    {
                        IsGenericMethod: true, Name: nameof(Queryable.OrderBy) or nameof(Queryable.OrderByDescending)
                        or nameof(Queryable.ThenBy) or nameof(Queryable.ThenByDescending)
                    } method,
                    Arguments: [var source, var key],
                } ||
                (method.DeclaringType != typeof(Queryable) && method.DeclaringType != typeof(Enumerable)) ||
                Unquoted(key) is not { Body: var body } lambda || Made(body) is not { } value)
            {
                return visited;
            }

            var keyed = Expression.Lambda(value, lambda.Parameters);
            var ordering = method.GetGenericMethodDefinition().MakeGenericMethod(method.GetGenericArguments()[0], value.Type);
            return Expression.Call(ordering, source, key is UnaryExpression { NodeType: ExpressionType.Quote } ? Expression.Quote(keyed) : keyed);
        }

        // The value a value object of one value was made of where it is read: `new Litres(x)` → x.
        private Expression? Made(Expression node) =>
            node is NewExpression { Arguments: [var value] } made && _made.Contains(made) ? value : null;

        // One side of a comparison as the value it holds: made of it, a null, or a value object's own Value.
        [UnconditionalSuppressMessage("Trimming", "IL2075",
            Justification = "A one-value value object's Value, which its column's converter reads and the model roots.")]
        private Expression? Held(Expression side, Type value)
        {
            if (Made(side) is { } made)
            {
                return made;
            }

            if (side is ConstantExpression { Value: null } || side is DefaultExpression)
            {
                return Expression.Constant(null, Lifted(value));
            }

            return typeof(Value).IsAssignableFrom(side.Type) && side.Type.GetProperty(nameof(Number.Value)) is { } held &&
                   (held.PropertyType == value || held.PropertyType == Nullable.GetUnderlyingType(value))
                ? Expression.Property(side, held)
                : null;
        }

        private static Expression Lift(Expression node, bool lifted) =>
            lifted && node.Type.IsValueType && Nullable.GetUnderlyingType(node.Type) is null ? Expression.Convert(node, Lifted(node.Type)) : node;

        [UnconditionalSuppressMessage("AOT", "IL3050",
            Justification = "Nullable<T> over a value a column holds, a value type the model already holds.")]
        private static Type Lifted(Type type) =>
            type.IsValueType && Nullable.GetUnderlyingType(type) is null ? typeof(Nullable<>).MakeGenericType(type) : type;

        private static LambdaExpression? Unquoted(Expression node) => node switch
        {
            UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression quoted } => quoted,
            LambdaExpression lambda => lambda,
            _ => null,
        };

        private static Expression Fit(Expression node, Type type) => node.Type == type ? node : Expression.Convert(node, type);
    }
}
