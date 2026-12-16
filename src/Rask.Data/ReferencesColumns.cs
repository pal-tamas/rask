using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     A <see cref="References{TTarget}" /> a declaration names by itself — <c>within: f =&gt; f.CountedAt</c> — read as the
///     column it is mapped to, in a query and in memory alike, so the row's group is the id the column holds.
/// </summary>
internal static class ReferencesColumns
{
    // EF.Property<object?>(e, ""), captured from a real expression and opened to its definition, so the trimmer can follow it.
    private static readonly MethodInfo EfProperty =
        ((MethodCallExpression)((Expression<Func<object, object?>>)(e => EF.Property<object?>(e, ""))).Body)
        .Method.GetGenericMethodDefinition();

    private static readonly MethodInfo ReadKey =
        ((MethodCallExpression)((Expression<Func<object, object?>>)(e => ReferencesKeys.Read(e, ""))).Body).Method;

    /// <summary>
    ///     <c>row =&gt; row.CountedAt</c>, a reference of the row, as <c>row =&gt; EF.Property&lt;PistolId?&gt;(row, "CountedAtId")</c>;
    ///     any other lambda as it is.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "EF.Property<T> is closed over a mapped column's own type, which the model already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "As above: the type argument is a mapped column's type.")]
    internal static LambdaExpression AsColumn(LambdaExpression lambda)
    {
        var row = lambda.Parameters[0];
        var body = lambda.Body is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } cast ? cast.Operand : lambda.Body;
        return ReferencesKeys.Any && body is MemberExpression { Member: PropertyInfo property } member && member.Expression == row &&
               ReferencesKeys.Find(row.Type, property.Name) is { } declaration
            ? Expression.Lambda(Expression.Call(EfProperty.MakeGenericMethod(declaration.Key), row, Expression.Constant(declaration.KeyName)), row)
            : lambda;
    }

    /// <summary>The column a reference's name stands for — <c>CountedAt</c> is <c>CountedAtId</c> — or null for any other member.</summary>
    internal static string? ColumnOf(Type entity, string member) =>
        ReferencesKeys.Any ? ReferencesKeys.Find(entity, member)?.KeyName : null;

    /// <summary>
    ///     <paramref name="lambda" /> to run in memory: each <c>EF.Property</c> of a reference's column reads the id the
    ///     reference holds, as the column would.
    /// </summary>
    internal static LambdaExpression InMemory(LambdaExpression lambda) =>
        ReferencesKeys.Any ? (LambdaExpression)new Reader().Visit(lambda) : lambda;

    /// <summary>Whether <paramref name="call" /> is <c>EF.Property&lt;T&gt;(row, "…")</c>: the column it names, or null.</summary>
    internal static string? PropertyCalled(MethodCallExpression call) =>
        call.Method.IsGenericMethod && call.Method.GetGenericMethodDefinition() == EfProperty &&
        call.Arguments[1] is ConstantExpression { Value: string column }
            ? column
            : null;

    private sealed class Reader : ExpressionVisitor
    {
        protected override Expression VisitMethodCall(MethodCallExpression node) =>
            PropertyCalled(node) is { } column && ReferencesKeys.IsColumn(node.Arguments[0].Type, column)
                ? Expression.Convert(Expression.Call(ReadKey, Expression.Convert(Visit(node.Arguments[0]), typeof(object)), node.Arguments[1]), node.Type)
                : base.VisitMethodCall(node);
    }
}
