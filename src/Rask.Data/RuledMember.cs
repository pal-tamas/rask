using System.Linq.Expressions;

namespace Rask.Data;

/// <summary>
///     The member of an aggregate a rule names from inside it — <c>() =&gt; HeldBy</c> is <c>HeldBy</c>, and
///     <c>() =&gt; Total.Amount</c> the value object <c>Total</c> it is part of — for <c>IsChanged(…)</c>.
/// </summary>
internal static class RuledMember
{
    /// <summary>The name of the aggregate's own member <paramref name="member" /> reads.</summary>
    /// <exception cref="ArgumentException">It reads no member of <paramref name="owner" />.</exception>
    internal static string Of(Expression<Func<object?>> member, Type owner, string parameter)
    {
        if (member is null)
        {
            throw new ArgumentNullException(parameter);
        }

        var body = member.Body;
        while (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert)
        {
            body = convert.Operand;
        }

        // The innermost access is the aggregate's own: the one read off `this`.
        MemberExpression? own = null;
        while (body is MemberExpression access)
        {
            own = access;
            body = access.Expression!;
        }

        return own is not null && body is ConstantExpression { Value: { } self } && owner.IsInstanceOfType(self)
            ? own.Member.Name
            : throw new ArgumentException($"'{member.Body}' is no member of {owner.Name}: write it as () => Member.", parameter);
    }

    /// <summary>The names <paramref name="members" /> read, as <see cref="Of" /> takes each.</summary>
    internal static HashSet<string> All(Expression<Func<object?>>[] members, Type owner, string parameter)
    {
        if (members is null)
        {
            throw new ArgumentNullException(parameter);
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in members)
        {
            names.Add(Of(member, owner, parameter));
        }

        return names;
    }
}
