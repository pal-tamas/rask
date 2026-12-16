using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Query;

namespace Rask.Data;

/// <summary>
///     An <c>UpdateWhere</c>'s setters with each <see cref="References{TTarget}" /> written as its column:
///     <c>s.SetProperty(t =&gt; t.Vehicle, vehicleId)</c> sets <c>VehicleId</c> to the id, and
///     <c>s.SetProperty(t =&gt; t.Vehicle, t =&gt; t.Previous)</c> copies the other reference's column.
/// </summary>
internal static class ReferencesSetters
{
    private static readonly MethodInfo AsStoredMethod =
        ((Func<object?, object?>)ReferencesKeys.AsStored).Method;

    /// <summary><paramref name="set" />, run into <paramref name="into" /> — a reference's setter as its column's.</summary>
    internal static void Apply<T>(Action<UpdateSettersBuilder<T>> set, UpdateSettersBuilder<T> into)
        where T : class
    {
        if (!ReferencesKeys.Any)
        {
            set(into);
            return;
        }

#pragma warning disable EF1001 // the builder EF Core itself hands ExecuteUpdate: read on a copy, then written into the real one
        var written = new UpdateSettersBuilder<T>();
        set(written);
        foreach (var (property, value) in written.BuildSettersExpression().Expressions.Cast<NewExpression>()
                     .Select(static setter => ((LambdaExpression)setter.Arguments[0], setter.Arguments[1])))
        {
            var column = ReferencesColumns.AsColumn(property);
            if (column == property)
            {
                _ = value is LambdaExpression computed ? into.SetProperty(property, computed) : into.SetProperty(property, value);
            }
            else if (value is LambdaExpression computed)
            {
                into.SetProperty(column, Expression.Lambda(Held(computed.Body, column.ReturnType), computed.Parameters));
            }
            else
            {
                into.SetProperty(column, Expression.Constant(ReferencesKeys.AsStored(Constant(value)), column.ReturnType));
            }
        }
#pragma warning restore EF1001
    }

    // A value lambda's reference as the id its column holds: another reference of the row is that column, anything else
    // the id it holds, read as the statement is sent.
    private static Expression Held(Expression value, Type key)
    {
        var body = value is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } cast ? cast.Operand : value;
        if (body is MemberExpression { Expression: ParameterExpression row } member)
        {
            var read = Expression.Lambda(member, row);
            if (ReferencesColumns.AsColumn(read) is var column && column != read)
            {
                return column.Body.Type == key ? column.Body : Expression.Convert(column.Body, key);
            }
        }

        return Expression.Convert(Expression.Call(AsStoredMethod, Expression.Convert(value, typeof(object))), key);
    }

    // The value SetProperty(selector, value) wrapped as a constant — boxed when it is a value type.
    private static object? Constant(Expression value)
    {
        var held = value is UnaryExpression { NodeType: ExpressionType.Convert } boxed ? boxed.Operand : value;
        return held is ConstantExpression constant
            ? constant.Value
            : throw new InvalidOperationException($"A setter's value '{value}' is neither a constant nor a lambda.");
    }
}
