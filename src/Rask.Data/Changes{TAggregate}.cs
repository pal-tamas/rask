using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rask.Data;

/// <summary>
///     What one save changed of an aggregate, as its generated <c>XUpdated</c> event carries it:
///     <c>e.Changed.Has(s =&gt; s.InvoiceNumber)</c> asks whether a member changed, <c>e.Changed.Was(s =&gt; s.Quantity)</c>
///     reads the value it had before.
/// </summary>
/// <remarks>
///     <para>
///         A member is the aggregate's own: a column, a value object, a collection of values, or a collection of children
///         (<c>Has(s =&gt; s.Lines)</c> is true when a line was added, removed or changed). A path into a value object
///         (<c>s =&gt; s.Total.Amount</c>) asks about the value object it is part of.
///     </para>
///     <para>
///         <see cref="Was{TValue}" /> reads what a column, a value object or a collection of values held before the save.
///         Children and a <c>BelongsTo</c> carry no old value — what changed among them is the child rows' own business, and a handler reloads
///         what it needs.
///     </para>
///     <para>Stored with the event, so it travels through the outbox like any other event's fields.</para>
/// </remarks>
/// <typeparam name="TAggregate">The aggregate the save changed.</typeparam>
public sealed class Changes<TAggregate>
    where TAggregate : class
{
    private readonly HashSet<string> _members;

    /// <summary>Records what a save changed. Made by Rask (and by a test, standing in for a save).</summary>
    /// <param name="members">The names of the members the save changed.</param>
    /// <param name="before">What each changed member held before, by name; a child collection has no entry.</param>
    [JsonConstructor]
    public Changes(IReadOnlyList<string> members, IReadOnlyDictionary<string, object?> before)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(before);
        Members = members;
        Before = before;
        _members = new HashSet<string>(members, StringComparer.Ordinal);
    }

    /// <summary>The names of the members the save changed, in the aggregate's order.</summary>
    public IReadOnlyList<string> Members { get; }

    /// <summary>What each changed member held before the save, by name. Read it through <see cref="Was{TValue}" />.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public IReadOnlyDictionary<string, object?> Before { get; }

    /// <summary>Whether the save changed <paramref name="member" />: <c>e.Changed.Has(s =&gt; s.InvoiceNumber)</c>.</summary>
    /// <param name="member">The member, as a lambda over the aggregate.</param>
    /// <returns><see langword="true" /> when it changed.</returns>
    public bool Has(Expression<Func<TAggregate, object?>> member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return _members.Contains(Path(member)[0].Name);
    }

    /// <summary>
    ///     What <paramref name="member" /> held before the save: <c>e.Changed.Was(s =&gt; s.Quantity)</c>. Ask
    ///     <see cref="Has" /> first: a member the save left alone has no old value here.
    /// </summary>
    /// <typeparam name="TValue">The member's type.</typeparam>
    /// <param name="member">The member, as a lambda over the aggregate.</param>
    /// <returns>The value before the save.</returns>
    /// <exception cref="InvalidOperationException">The save did not change it, or it is a collection of children or a <c>BelongsTo</c>.</exception>
    public TValue Was<TValue>(Expression<Func<TAggregate, TValue>> member)
    {
        ArgumentNullException.ThrowIfNull(member);
        var path = Path(member);
        var top = path[0];
        if (!_members.Contains(top.Name))
        {
            throw new InvalidOperationException(
                $"{typeof(TAggregate).Name}.{top.Name} did not change in this save, so it has no old value: ask Changed.Has(…) first.");
        }

        if (!Before.TryGetValue(top.Name, out var old))
        {
            throw new InvalidOperationException(
                $"{typeof(TAggregate).Name}.{top.Name} is a collection of children or a BelongsTo, which carries no old value: reload what the handler needs.");
        }

        var value = Read(old, Type(top));
        for (var i = 1; i < path.Count && value is not null; i++)
        {
            value = Value(path[i], value);
        }

        return value is null ? default! : (TValue)value;
    }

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

    // s => s.Total.Amount → [Total, Amount]; a boxing conversion around it is looked through.
    private static List<MemberInfo> Path(LambdaExpression member)
    {
        var body = member.Body;
        while (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert)
        {
            body = convert.Operand;
        }

        var path = new List<MemberInfo>();
        while (body is MemberExpression access)
        {
            path.Insert(0, access.Member);
            body = access.Expression!;
        }

        return body is ParameterExpression && path.Count > 0
            ? path
            : throw new ArgumentException($"'{body}' is not a member of {typeof(TAggregate).Name}: write it as s => s.Member.", nameof(member));
    }
}
