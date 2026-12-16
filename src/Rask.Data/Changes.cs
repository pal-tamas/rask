using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;

namespace Rask.Data;

/// <summary>
///     What a save changes of an aggregate, as its <c>Updating(changed)</c> is told it:
///     <c>changed.Has(() =&gt; Price)</c> asks whether a member changes, <c>changed.Was(() =&gt; Price)</c> reads the value it
///     held before, <c>changed.AnyExcept(() =&gt; HeldBy)</c> whether anything else does. Its <c>XUpdated</c> event carries
///     the same answer as a <see cref="Changes{TAggregate}" />.
/// </summary>
/// <remarks>
///     <para>
///         A member is the aggregate's own, by the name it is written with: a column, a <c>References</c> (<c>HeldBy</c>, not
///         its column <c>HeldById</c>), a value object (<c>() =&gt; Total.Amount</c> asks about <c>Total</c>), or a collection
///         of children, changed when a row of it is added, changed or removed. The key, the version, the stamps and the
///         tenant are the save's own bookkeeping, never a change, and a value set back to what was read is no change either.
///     </para>
///     <para>
///         <see cref="Was{TValue}(Expression{Func{TValue}})" /> reads what a column, a value object or a collection of values
///         held before. Children and a <c>References</c> carry no old value: the old rows are the children's business, the
///         old target another aggregate's.
///     </para>
/// </remarks>
public class Changes
{
    private readonly HashSet<string> _members;
    private readonly Type _aggregate;

    /// <summary>Records what a save changes of an aggregate. Made by Rask (and by a test, standing in for a save).</summary>
    /// <param name="aggregate">The aggregate's type.</param>
    /// <param name="members">The names of the members the save changes.</param>
    /// <param name="before">What each changed member held before, by name; a child collection has no entry.</param>
    public Changes(Type aggregate, IReadOnlyList<string> members, IReadOnlyDictionary<string, object?> before)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(before);
        _aggregate = aggregate;
        Members = members;
        Before = before;
        _members = new HashSet<string>(members, StringComparer.Ordinal);
    }

    /// <summary>The names of the members the save changes, in the aggregate's order.</summary>
    public IReadOnlyList<string> Members { get; }

    /// <summary>What each changed member held before the save, by name. Read it through <c>Was(…)</c>.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public IReadOnlyDictionary<string, object?> Before { get; }

    /// <summary>Whether the save changes <paramref name="member" />: <c>changed.Has(() =&gt; Price)</c>.</summary>
    /// <param name="member">The aggregate's own member, as <c>() =&gt; Member</c>.</param>
    /// <returns><see langword="true" /> when it changes.</returns>
    /// <exception cref="ArgumentException">It reads no member of the aggregate.</exception>
    public bool Has(Expression<Func<object?>> member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return _members.Contains(Own(member)[0].Name);
    }

    /// <summary>
    ///     Whether the save changes a member other than <paramref name="members" />:
    ///     <c>changed.AnyExcept(() =&gt; HeldBy, () =&gt; FuelingId)</c>. With none named, whether it changes anything.
    /// </summary>
    /// <param name="members">The members whose change does not count, each as <c>() =&gt; Member</c>.</param>
    /// <returns><see langword="true" /> when a member not among them changes.</returns>
    /// <exception cref="ArgumentException">One reads no member of the aggregate.</exception>
    public bool AnyExcept(params Expression<Func<object?>>[] members)
    {
        ArgumentNullException.ThrowIfNull(members);
        var except = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in members)
        {
            except.Add(Own(member)[0].Name);
        }

        return Members.Any(m => !except.Contains(m));
    }

    /// <summary>
    ///     What <paramref name="member" /> held before the save: <c>changed.Was(() =&gt; Price)</c>. Ask
    ///     <see cref="Has(Expression{Func{object}})" /> first: a member the save leaves alone has no old value here.
    /// </summary>
    /// <typeparam name="TValue">The member's type.</typeparam>
    /// <param name="member">The aggregate's own member, as <c>() =&gt; Member</c>.</param>
    /// <returns>The value before the save.</returns>
    /// <exception cref="InvalidOperationException">The save does not change it, or it is a collection of children or a <c>References</c>.</exception>
    public TValue Was<TValue>(Expression<Func<TValue>> member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return WasAt<TValue>(Own(member));
    }

    /// <summary>Whether the member named <paramref name="name" /> changed.</summary>
    private protected bool Contains(string name) => _members.Contains(name);

    /// <summary>The old value at <paramref name="path" />, its first member the aggregate's own.</summary>
    private protected TValue WasAt<TValue>(List<MemberInfo> path)
    {
        var top = path[0];
        if (!_members.Contains(top.Name))
        {
            throw new InvalidOperationException(
                $"{_aggregate.Name}.{top.Name} did not change in this save, so it has no old value: ask Has(…) first.");
        }

        if (!Before.TryGetValue(top.Name, out var old))
        {
            throw new InvalidOperationException(
                $"{_aggregate.Name}.{top.Name} is a collection of children or a References, which carries no old value: reload what you need.");
        }

        var value = Read(old, Type(top));
        for (var i = 1; i < path.Count && value is not null; i++)
        {
            value = Value(path[i], value);
        }

        return value is null ? default! : (TValue)value;
    }

    /// <summary>The members <paramref name="member" /> reads, outermost first, when <paramref name="root" /> accepts what it reads them off.</summary>
    private protected static List<MemberInfo>? Path(LambdaExpression member, Func<Expression, bool> root)
    {
        var body = member.Body;
        while (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert)
        {
            body = convert.Operand;
        }

        var path = new List<MemberInfo>();
        while (body is MemberExpression { Expression: { } inner } access)
        {
            path.Insert(0, access.Member);
            body = inner;
        }

        return path.Count > 0 && root(body) ? path : null;
    }

    // () => Total.Amount, written inside the aggregate: [Total, Amount], read off `this`.
    private List<MemberInfo> Own(LambdaExpression member) =>
        Path(member, body => body is ConstantExpression { Value: { } self } && _aggregate.IsInstanceOfType(self)) ??
        throw new ArgumentException($"'{member.Body}' is no member of {_aggregate.Name}: write it as () => Member.", nameof(member));

    // Read back from the outbox, a stored value is JSON: read as the member's own type.
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The member's type is the aggregate's own, which EF keeps with its properties.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The member's type is the aggregate's own, which EF keeps with its properties.")]
    private static object? Read(object? stored, Type type) =>
        stored is JsonElement json ? json.Deserialize(type, ChangesJson.Options) : stored;

    private static Type Type(MemberInfo member) => member switch
    {
        PropertyInfo property => property.PropertyType,
        FieldInfo field => field.FieldType,
        _ => typeof(object),
    };

    private static object? Value(MemberInfo member, object target) => member switch
    {
        PropertyInfo property => property.GetValue(target),
        FieldInfo field => field.GetValue(target),
        _ => null,
    };
}
