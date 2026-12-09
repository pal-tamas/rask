using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;

namespace Rask.Data;

/// <summary>
///     Reads a <c>Unique&lt;T&gt;</c> in a query as the value it wraps: <c>d.Name == name</c> is the column compared with the
///     name, <c>DriverName n = d.Name</c> the column read as the name, <c>d.Name.Contains(typed)</c> the column's <c>LIKE</c>.
/// </summary>
/// <remarks>
///     The comparison becomes the column compared with the value wrapped, which EF Core reads as a parameter through the
///     property's own converter; the rest read <c>Unique&lt;T&gt;.Value</c>, which <see cref="ValueObjectMemberTranslator" />
///     reads as the column itself. A read face holds the value, not the wrapper, and needs none of it.
/// </remarks>
internal sealed class UniqueQueryRewrite : ExpressionVisitor
{
    /// <summary>The one instance: it holds nothing.</summary>
    public static readonly UniqueQueryRewrite Instance = new();

    private static readonly PropertyInfo TextValue = typeof(Text).GetProperty(nameof(Text.Value))!;

    private static readonly MethodInfo Contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;

    private static readonly MethodInfo StartsWith = typeof(string).GetMethod(nameof(string.StartsWith), [typeof(string)])!;

    private static readonly MethodInfo EndsWith = typeof(string).GetMethod(nameof(string.EndsWith), [typeof(string)])!;

    private UniqueQueryRewrite()
    {
    }

    protected override Expression VisitBinary(BinaryExpression node)
    {
        if (node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual && node.Method is { } method && IsUnique(method.DeclaringType))
        {
            var (unique, other) = ValueOf(node.Left.Type) is not null ? (node.Left, node.Right) : (node.Right, node.Left);
            var wrapped = Wrapped(Visit(unique), Visit(other));
            return node.NodeType == ExpressionType.Equal
                ? Expression.ReferenceEqual(wrapped.Unique, wrapped.Other)
                : Expression.ReferenceNotEqual(wrapped.Unique, wrapped.Other);
        }

        return base.VisitBinary(node);
    }

    // DriverName name = d.Name: the column read as the name.
    protected override Expression VisitUnary(UnaryExpression node)
    {
        if (node.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked &&
            node.Method is { Name: "op_Implicit" } method && IsUnique(method.DeclaringType) &&
            ValueOf(node.Operand.Type) is { } value)
        {
            var read = Expression.Property(Visit(node.Operand), Held(node.Operand.Type));
            return node.Type == value ? read : Expression.Convert(read, node.Type);
        }

        return base.VisitUnary(node);
    }

    // d.Name.Contains(typed): the text's own search, on the column.
    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node.Method.DeclaringType == typeof(UniqueTextSearch) && node.Arguments is [var unique, var typed] &&
            Searched(node.Method.Name) is { } search)
        {
            var text = Expression.Property(Visit(unique), Held(unique.Type));
            return Expression.Call(Expression.Property(text, TextValue), search, Visit(typed));
        }

        return base.VisitMethodCall(node);
    }

    // The unique side, and the other side wrapped as one too: a null stays a null of the unique type.
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "A Unique<T>'s conversions are public, and the app's own code calls them where it wrote the comparison.")]
    private static (Expression Unique, Expression Other) Wrapped(Expression unique, Expression other)
    {
        if (other.Type == unique.Type || (other is ConstantExpression { Value: null } && !other.Type.IsValueType))
        {
            return (unique, other.Type == unique.Type ? other : Expression.Constant(null, unique.Type));
        }

        var wrap = unique.Type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => string.Equals(m.Name, "op_Implicit", StringComparison.Ordinal) && m.ReturnType == unique.Type);
        var parameter = wrap.GetParameters()[0].ParameterType;
        return (unique, Expression.Convert(other.Type == parameter ? other : Expression.Convert(other, parameter), unique.Type, wrap));
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Unique<T>.Value is public, and the app's own query reads it where it names the property.")]
    private static PropertyInfo Held(Type unique) => unique.GetProperty(nameof(Unique<int>.Value))!;

    private static bool IsUnique(Type? type) => type is not null && ValueOf(type) is not null;

    // The T of the Unique<T> a type is, or derives from.
    private static Type? ValueOf(Type type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(Unique<>))
            {
                return current.GetGenericArguments()[0];
            }
        }

        return null;
    }

    private static MethodInfo? Searched(string name) => name switch
    {
        nameof(UniqueTextSearch.Contains) => Contains,
        nameof(UniqueTextSearch.StartsWith) => StartsWith,
        nameof(UniqueTextSearch.EndsWith) => EndsWith,
        _ => null,
    };
}
