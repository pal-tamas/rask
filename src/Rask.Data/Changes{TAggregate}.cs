using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json.Serialization;

namespace Rask.Data;

/// <summary>
///     What one save changed of an aggregate, as its generated <c>XUpdated</c> event carries it:
///     <c>e.Changed.Has(s =&gt; s.InvoiceNumber)</c> asks whether a member changed, <c>e.Changed.Was(s =&gt; s.Quantity)</c>
///     reads the value it had before — the same answer the aggregate's own <c>Updating(changed)</c> was given.
/// </summary>
/// <remarks>
///     <para>
///         A member is the aggregate's own: a column, a value object, a collection of values, or a collection of children
///         (<c>Has(s =&gt; s.Lines)</c> is true when a line was added, removed or changed). A path into a value object
///         (<c>s =&gt; s.Total.Amount</c>) asks about the value object it is part of.
///     </para>
///     <para>
///         <see cref="Was{TValue}(Expression{Func{TAggregate, TValue}})" /> reads what a column, a value object or a collection
///         of values held before the save. Children and a <c>References</c> carry no old value — what changed among them is
///         the child rows' own business, and a handler reloads what it needs.
///     </para>
///     <para>Stored with the event, so it travels through the outbox like any other event's fields.</para>
/// </remarks>
/// <typeparam name="TAggregate">The aggregate the save changed.</typeparam>
public sealed class Changes<TAggregate> : Changes
    where TAggregate : class
{
    /// <summary>Records what a save changed. Made by Rask (and by a test, standing in for a save).</summary>
    /// <param name="members">The names of the members the save changed.</param>
    /// <param name="before">What each changed member held before, by name; a child collection has no entry.</param>
    [JsonConstructor]
    public Changes(IReadOnlyList<string> members, IReadOnlyDictionary<string, object?> before)
        : base(typeof(TAggregate), members, before)
    {
    }

    /// <summary>Whether the save changed <paramref name="member" />: <c>e.Changed.Has(s =&gt; s.InvoiceNumber)</c>.</summary>
    /// <param name="member">The member, as a lambda over the aggregate.</param>
    /// <returns><see langword="true" /> when it changed.</returns>
    public bool Has(Expression<Func<TAggregate, object?>> member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return Contains(Over(member)[0].Name);
    }

    /// <summary>
    ///     What <paramref name="member" /> held before the save: <c>e.Changed.Was(s =&gt; s.Quantity)</c>. Ask
    ///     <see cref="Has(Expression{Func{TAggregate, object}})" /> first: a member the save left alone has no old value here.
    /// </summary>
    /// <typeparam name="TValue">The member's type.</typeparam>
    /// <param name="member">The member, as a lambda over the aggregate.</param>
    /// <returns>The value before the save.</returns>
    /// <exception cref="InvalidOperationException">The save did not change it, or it is a collection of children or a <c>References</c>.</exception>
    public TValue Was<TValue>(Expression<Func<TAggregate, TValue>> member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return WasAt<TValue>(Over(member));
    }

    // s => s.Total.Amount → [Total, Amount]; a boxing conversion around it is looked through.
    private static List<MemberInfo> Over(LambdaExpression member) =>
        Path(member, static body => body is ParameterExpression) ??
        throw new ArgumentException($"'{member.Body}' is not a member of {typeof(TAggregate).Name}: write it as s => s.Member.", nameof(member));
}
