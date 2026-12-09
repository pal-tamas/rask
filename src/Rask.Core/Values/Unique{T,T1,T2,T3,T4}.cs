using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace Rask.Values;

/// <summary>
///     A value no other row holds within the rest of its key, which the type arguments say:
///     <c>Unique&lt;DriverName, Tenant&gt;</c> within the row's tenant, <c>Unique&lt;PistolNumber, Pump&gt;</c> within its pump,
///     <c>Unique&lt;InvoiceNumber, Provider, Country, Tenant&gt;</c> together with the provider and the country the row references,
///     <c>Unique&lt;CompanyId, WaitingForDistribution, Tenant&gt;</c> among the rows a condition keeps.
/// </summary>
/// <remarks>Everything else is <see cref="Unique{T}" />'s: the conversions, the comparison, the query, the form, the JSON.</remarks>
/// <typeparam name="T">The value.</typeparam>
/// <typeparam name="T1">
///     Part 1 of the rest of the key: the row's tenant, an aggregate the row references or is a child of, an
///     <see cref="UniqueWhen{TAggregate}" /> condition.
/// </typeparam>
/// <typeparam name="T2">
///     Part 2 of the rest of the key: the row's tenant, an aggregate the row references or is a child of, an
///     <see cref="UniqueWhen{TAggregate}" /> condition.
/// </typeparam>
/// <typeparam name="T3">
///     Part 3 of the rest of the key: the row's tenant, an aggregate the row references or is a child of, an
///     <see cref="UniqueWhen{TAggregate}" /> condition.
/// </typeparam>
/// <typeparam name="T4">
///     Part 4 of the rest of the key: the row's tenant, an aggregate the row references or is a child of, an
///     <see cref="UniqueWhen{TAggregate}" /> condition.
/// </typeparam>
[JsonConverter(typeof(UniqueJsonConverterFactory))]
#pragma warning disable S2326 // the type arguments are read by the generator, which turns them into the index's key
public record Unique<T, T1, T2, T3, T4> : Unique<T>
#pragma warning restore S2326
    where T : notnull
{
    /// <summary>Wraps <paramref name="value" />.</summary>
    /// <param name="value">The value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value" /> is null.</exception>
    public Unique(T value)
        : base(value)
    {
    }

    /// <summary>The value, wrapped: <c>pistol.Number = number;</c> — null for none.</summary>
    /// <param name="value">The value.</param>
#pragma warning disable CA2225 // the named alternate is the constructor, as Unique<T>'s is
    [return: NotNullIfNotNull(nameof(value))]
    public static implicit operator Unique<T, T1, T2, T3, T4>?(T? value) => value is null ? null : new Unique<T, T1, T2, T3, T4>(value);
#pragma warning restore CA2225

#pragma warning disable S3875 // == is the value's, as Unique<T>'s is; declared again so the record's own == is no rival
    /// <summary>Whether <paramref name="left" /> holds <paramref name="right" />: <c>driver.Name == name</c>.</summary>
    /// <param name="left">The unique value, or null.</param>
    /// <param name="right">The value, or null.</param>
    /// <returns>Whether both are null, or the value equals.</returns>
    public static bool operator ==(Unique<T, T1, T2, T3, T4>? left, T? right) => (Unique<T>?)left == right;

    /// <summary>Whether <paramref name="left" /> does not hold <paramref name="right" />.</summary>
    /// <param name="left">The unique value, or null.</param>
    /// <param name="right">The value, or null.</param>
    /// <returns>The opposite of <c>==</c>.</returns>
    public static bool operator !=(Unique<T, T1, T2, T3, T4>? left, T? right) => !((Unique<T>?)left == right);

    /// <summary>Whether <paramref name="right" /> holds <paramref name="left" />: <c>name == driver.Name</c>.</summary>
    /// <param name="left">The value, or null.</param>
    /// <param name="right">The unique value, or null.</param>
    /// <returns>Whether both are null, or the value equals.</returns>
    public static bool operator ==(T? left, Unique<T, T1, T2, T3, T4>? right) => (Unique<T>?)right == left;

    /// <summary>Whether <paramref name="right" /> does not hold <paramref name="left" />.</summary>
    /// <param name="left">The value, or null.</param>
    /// <param name="right">The unique value, or null.</param>
    /// <returns>The opposite of <c>==</c>.</returns>
    public static bool operator !=(T? left, Unique<T, T1, T2, T3, T4>? right) => !((Unique<T>?)right == left);
#pragma warning restore S3875
}
