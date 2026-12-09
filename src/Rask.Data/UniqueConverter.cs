using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

/// <summary>
///     A <c>Unique&lt;T&gt;</c> property's converter, seen without its types: what a query reading its value, and a read face
///     holding the value itself, read the column through.
/// </summary>
internal interface IUniqueConverter
{
    /// <summary>The value's own converter, from <c>T</c> to the column.</summary>
    ValueConverter Inner { get; }

    /// <summary>How two values of <c>T</c> compare.</summary>
    ValueComparer InnerComparer { get; }

    /// <summary><c>Unique&lt;T&gt;.Value</c>, the member a query reads the value through.</summary>
    PropertyInfo Value { get; }
}

/// <summary>
///     Stores a <c>Unique&lt;T&gt;</c> as the column of the value it wraps: <c>u =&gt; inner(u.Value)</c> one way,
///     <c>c =&gt; new Unique&lt;T&gt;(inner(c))</c> the other — the very column <c>T</c> has, so wrapping a property is no
///     column change.
/// </summary>
/// <typeparam name="TUnique">The property's type.</typeparam>
/// <typeparam name="T">The value it wraps.</typeparam>
/// <typeparam name="TValue">The column's value.</typeparam>
internal sealed class UniqueConverter<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TUnique, T, TValue>(
    ValueConverter<T, TValue> inner,
    ValueComparer<T> innerComparer)
    : ValueConverter<TUnique, TValue>(ToColumn(inner), FromColumn(inner)), IUniqueConverter
    where TUnique : Unique<T>
    where T : notnull
{
    private static readonly PropertyInfo ValueProperty = typeof(Unique<T>).GetProperty(nameof(Unique<T>.Value))!;

    public ValueConverter Inner { get; } = inner;

    public ValueComparer InnerComparer { get; } = innerComparer;

    public PropertyInfo Value => ValueProperty;

    /// <summary>Compares two unique values by the values they wrap, and snapshots one by a copy of its value.</summary>
    public ValueComparer<TUnique> Comparer { get; } = new(
        (a, b) => (object?)a == null ? (object?)b == null : (object?)b != null && innerComparer.Equals(a.Value, b.Value),
        v => (object?)v == null ? 0 : innerComparer.GetHashCode(v.Value),
        v => (object?)v == null ? v! : Wrap(innerComparer.Snapshot(v.Value)));

    // u => inner(u.Value)
    private static Expression<Func<TUnique, TValue>> ToColumn(ValueConverter<T, TValue> inner)
    {
        var unique = Expression.Parameter(typeof(TUnique), "unique");
        var toColumn = inner.ConvertToProviderExpression;
        var body = ReplacingExpressionVisitor.Replace(toColumn.Parameters[0], Expression.Property(unique, ValueProperty), toColumn.Body);
        return Expression.Lambda<Func<TUnique, TValue>>(body, unique);
    }

    // c => new TUnique(inner(c))
    private static Expression<Func<TValue, TUnique>> FromColumn(ValueConverter<T, TValue> inner)
    {
        var fromColumn = inner.ConvertFromProviderExpression;
        var made = typeof(TUnique).GetConstructor([typeof(T)])
                   ?? throw new InvalidOperationException($"{typeof(TUnique).Name} has no constructor taking a {typeof(T).Name}.");
        return Expression.Lambda<Func<TValue, TUnique>>(Expression.New(made, fromColumn.Body), fromColumn.Parameters);
    }

    private static TUnique Wrap(T value) => (TUnique)Activator.CreateInstance(typeof(TUnique), value)!;
}
