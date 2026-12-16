using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     Reads a <see cref="References{TTarget}" /> — one the row holds or one its getter computes — in a query of its
///     aggregate as the column it is mapped to: <c>Where(f =&gt; f.Vehicle == vehicleId)</c> and <c>f.Vehicle == null</c> compare
///     <c>VehicleId</c>, and <c>OrderBy(f =&gt; f.Vehicle)</c> orders by it.
/// </summary>
/// <remarks>
///     A reference is held through its entity's indexer, so EF Core knows the column and not the property. Compared with an
///     id — the typed id's generated <c>==</c> keeps the id an id, so EF Core takes it as a parameter of the column's type —
///     it is the column compared with that id; compared with another row's reference, the two columns. The typed id's
///     generated conversion of a reference, <c>(VehicleId?)t.Vehicle</c>, is its column too, and so is the reference in the
///     generated <c>ids.Contains(t.Vehicle)</c> over a set of typed ids. A reference compared with a
///     reference value held outside the query is left as written, which EF Core cannot translate: RASK135 says to compare
///     the id.
/// </remarks>
internal sealed class ReferencesQueryRewrite : ExpressionVisitor, IQueryExpressionInterceptor
{
    /// <summary>The one instance: it holds nothing.</summary>
    public static readonly ReferencesQueryRewrite Instance = new();

    // EF.Property<object?>(e, ""), captured from a real expression and opened to its definition, so the trimmer can follow it.
    private static readonly MethodInfo EfProperty =
        ((MethodCallExpression)((Expression<Func<object, object?>>)(e => EF.Property<object?>(e, ""))).Body)
        .Method.GetGenericMethodDefinition();

    private static readonly MethodInfo QueryableContains =
        ((MethodCallExpression)((Expression<Func<IQueryable<int>, bool>>)(q => q.Contains(0))).Body).Method.GetGenericMethodDefinition();

    private static readonly MethodInfo EnumerableContains =
        ((MethodCallExpression)((Expression<Func<IEnumerable<int>, bool>>)(q => q.Contains(0))).Body).Method.GetGenericMethodDefinition();

    private static readonly MethodInfo EnumerableAny =
        ((MethodCallExpression)((Expression<Func<IEnumerable<int>, bool>>)(q => q.Any(_ => true))).Body).Method.GetGenericMethodDefinition();

    private static readonly FieldInfo BoxedValue = typeof(StrongBox<object?>).GetField(nameof(StrongBox<object?>.Value))!;

    private ReferencesQueryRewrite()
    {
    }

    /// <summary>
    ///     <c>row =&gt; row.Vehicle == key</c>, as the column compared with a parameter: the rows of <typeparamref name="T" /> whose
    ///     reference <paramref name="declaration" /> names the row <paramref name="key" /> is.
    /// </summary>
    /// <typeparam name="T">The entity declaring the reference.</typeparam>
    /// <param name="declaration">The reference.</param>
    /// <param name="key">The key of the row named, read as a parameter so every key shares one query plan.</param>
    /// <returns>The predicate.</returns>
    internal static Expression<Func<T, bool>> Naming<T>(ReferencesDeclaration declaration, object key)
    {
        var row = Expression.Parameter(typeof(T), "row");
        var type = Nullable(declaration.Key);
        var id = Expression.Convert(Expression.Field(Expression.Constant(new StrongBox<object?>(key)), BoxedValue), type);
        return Expression.Lambda<Func<T, bool>>(Expression.Equal(Lift(Key(row, declaration), type), id), row);
    }

    /// <summary>
    ///     <c>row =&gt; parents.Any(p =&gt; p.Id == row.Vehicle)</c>: the rows of <typeparamref name="T" /> whose reference
    ///     <paramref name="declaration" /> names one of <paramref name="parents" /> — a subquery, so no key is read first.
    /// </summary>
    /// <typeparam name="T">The entity declaring the reference.</typeparam>
    /// <typeparam name="TParent">The aggregate the reference names.</typeparam>
    /// <param name="declaration">The reference.</param>
    /// <param name="parents">The parents, as a query of the same context.</param>
    /// <param name="parentKey">The parents' key.</param>
    /// <returns>The predicate.</returns>
    internal static Expression<Func<T, bool>> NamingAny<T, TParent>(
        ReferencesDeclaration declaration, IQueryable<TParent> parents, IReadOnlyProperty parentKey)
    {
        var row = Expression.Parameter(typeof(T), "row");
        var parent = Expression.Parameter(typeof(TParent), "parent");
        var type = Nullable(declaration.Key);
        var same = Expression.Lambda<Func<TParent, bool>>(
            Expression.Equal(Lift(StoredProperty.Of(parent, parentKey), type), Lift(Key(row, declaration), type)), parent);
        return Expression.Lambda<Func<T, bool>>(
            Expression.Call(QueryableAny<TParent>.Method, parents.Expression, Expression.Quote(same)), row);
    }

    public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData)
    {
        var rewritten = ReferencesKeys.Any || ReferencesManyRows.Any ? Visit(queryExpression) : queryExpression;

        // A read face's `t.Provider == id` is its reference's column; `d.Name.Contains(typed)` the text's value.
        rewritten = ReadReferenceQueryRewrite.Rewrite(rewritten, eventData.Context?.Model);
        rewritten = TextQueryRewrite.Instance.Visit(rewritten);

        // An amount of a price read on its own is in the price's currency.
        return PricingQueryRewrite.Instance.Visit(rewritten);
    }

    protected override Expression VisitBinary(BinaryExpression node)
    {
        if (node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual &&
            (Compared(node.Left, node.Right) ?? Compared(node.Right, node.Left)) is var (key, id))
        {
            return node.NodeType == ExpressionType.Equal ? Expression.Equal(key, id) : Expression.NotEqual(key, id);
        }

        return base.VisitBinary(node);
    }

    // OrderBy(f => f.Pistol), ThenBy(f => f.Vehicle): the rows in the order of the reference's column.
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "Queryable's ordering closed over the query's row and a mapped column's own type, which the model already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "As above: the type arguments are the row's and a mapped column's.")]
    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node.Method.DeclaringType == typeof(Queryable) &&
            node.Method.Name is nameof(Queryable.OrderBy) or nameof(Queryable.OrderByDescending) or nameof(Queryable.ThenBy) or nameof(Queryable.ThenByDescending) &&
            node.Arguments is [var source, UnaryExpression { NodeType: ExpressionType.Quote, Operand: LambdaExpression { Parameters: [var row] } selector }] &&
            Column(selector.Body) is ({ } on, { } declaration) && on == row)
        {
            var ordering = node.Method.GetGenericMethodDefinition().MakeGenericMethod(row.Type, declaration.Key);
            return Expression.Call(ordering, Visit(source), Expression.Quote(Expression.Lambda(Key(row, declaration), row)));
        }

        // `filed.Contains(r.Corrects)`, the generated Contains of a typed id's set and a reference: the set holds the column.
        if (node is { Object: null, Method: { Name: nameof(Queryable.Contains), DeclaringType: { Namespace: "Rask.Data" } references } } &&
            references.Name.EndsWith("References", StringComparison.Ordinal) &&
            node.Arguments is [var ids, var reference] &&
            Column(reference) is var (referring, referred))
        {
            var set = node.Method.GetParameters()[0].ParameterType;
            var id = set.GetGenericArguments()[0];
            var contains = (typeof(IQueryable).IsAssignableFrom(set) ? QueryableContains : EnumerableContains).MakeGenericMethod(id);
            return Expression.Call(contains, Visit(ids), Lift(Key(referring, referred), id));
        }

        // `r.Cards.Contains(cardId)`, a ReferencesMany of a row of the query: an EXISTS over the set's table.
        if (SetContains(node) is { } exists)
        {
            return exists;
        }

        return base.VisitMethodCall(node);
    }

    // `r.Cards.Contains(id)` as `EF.Property<IEnumerable<Row>>(r, "<nav>").Any(c => EF.Property<CardId>(c, "CardId") == id)`.
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "Closed over a set's generated row type and a mapped key type, which the model already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "As above: the type arguments are a mapped row's and key's.")]
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "References<T>.Key is public and read by the set itself, so trimming keeps it on every closed References<T>.")]
    private MethodCallExpression? SetContains(MethodCallExpression node)
    {
        if (node is not { Method.Name: nameof(ReferencesMany<IEntity>.Contains), Object: MemberExpression { Expression: { } row, Member: PropertyInfo property }, Arguments: [var argument] } ||
            !ReferencesManyRows.Any ||
            node.Method.DeclaringType is not { IsGenericType: true } declaring ||
            declaring.GetGenericTypeDefinition() != typeof(ReferencesMany<>) ||
            ReferencesManyRows.Find(row.Type, property.Name) is not { } declaration)
        {
            return null;
        }

        var key = declaration.TargetKey;
        var id = Stripped(argument) is UnaryExpression { NodeType: ExpressionType.Convert, Method: not null, Operand: var inner } &&
                 Nullable(inner.Type) == Nullable(key)
            ? Lift(Visit(inner), key)
            : Expression.Convert(Expression.Property(Visit(argument), nameof(References<IEntity>.Key)), key);

        var element = Expression.Parameter(declaration.Row, "held");
        var same = Expression.Lambda(
            Expression.Equal(
                Expression.Call(EfProperty.MakeGenericMethod(key), element, Expression.Constant(declaration.TargetProperty)),
                id),
            element);
        var rows = Expression.Call(
            EfProperty.MakeGenericMethod(typeof(IEnumerable<>).MakeGenericType(declaration.Row)),
            Visit(row),
            Expression.Constant(declaration.Navigation));
        return Expression.Call(EnumerableAny.MakeGenericMethod(declaration.Row), rows, same);
    }

    // `(VehicleId?)t.Vehicle`, the typed id's generated conversion of a reference: the id it holds, which is its column —
    // in a projection, a Contains over ids, a join's key.
    protected override Expression VisitUnary(UnaryExpression node)
    {
        if (node is { NodeType: ExpressionType.Convert, Method: not null } &&
            Column(node.Operand) is var (row, declaration) && Nullable(node.Type) == Nullable(declaration.Key))
        {
            return Lift(Key(row, declaration), node.Type);
        }

        return base.VisitUnary(node);
    }

    // The reference's column and the id it is compared with, both of the column's nullable type — or null when one side is
    // no reference, or the other no id.
    private (Expression Key, Expression Id)? Compared(Expression reference, Expression other)
    {
        if (Column(reference) is not var (row, declaration))
        {
            return null;
        }

        var type = Nullable(declaration.Key);
        var id = Stripped(other) switch
        {
            ConstantExpression { Value: null } or DefaultExpression => Expression.Constant(null, type),

            // Another reference of a row to the same target: the two columns, `t.Vehicle == o.Vehicle`.
            var e when Column(e) is var (otherRow, otherDeclaration) => Nullable(otherDeclaration.Key) == type ? Lift(Key(otherRow, otherDeclaration), type) : null,
            var e when e.Type == declaration.Key || e.Type == type || Nullable(e.Type) == type => Lift(Visit(e), type),
            _ => null,
        };

        return id is null ? null : (Lift(Key(row, declaration), type), id);
    }

    // `f.Vehicle`, a reference of a row of the query: the row and the reference's declaration.
    private static (Expression Row, ReferencesDeclaration Declaration)? Column(Expression expression) =>
        Stripped(expression) is MemberExpression { Expression: { } row, Member: PropertyInfo property } &&
        ReferencesKeys.Find(row.Type, property.Name) is { } declaration
            ? (row, declaration)
            : null;

    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "EF.Property<T> is closed over a mapped column's own type, which the model already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: the type argument is a mapped column's type.")]
    private static MethodCallExpression Key(Expression row, ReferencesDeclaration declaration) =>
        Expression.Call(EfProperty.MakeGenericMethod(declaration.Key), row, Expression.Constant(declaration.KeyName));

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

    // Queryable.Any<TParent>(source, predicate), closed from a real expression, so the trimmer can follow it.
    private static class QueryableAny<TParent>
    {
        internal static readonly MethodInfo Method =
            ((MethodCallExpression)((Expression<Func<IQueryable<TParent>, bool>>)(q => q.Any(_ => true))).Body).Method;
    }
}
