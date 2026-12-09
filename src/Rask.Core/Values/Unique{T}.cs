using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Text.Json.Serialization;

namespace Rask.Values;

/// <summary>
///     A value no other row holds: <c>public Unique&lt;DriverName&gt; Name { get; private set; }</c> — across the whole table,
///     every tenant's rows included; <c>Unique&lt;DriverName, Tenant&gt;</c> within the row's tenant. The database's unique
///     index decides, and a save that breaks it is refused under the field, in the reader's language: "Ilyen név már szerepel."
/// </summary>
/// <remarks>
///     <para>
///         It is the value it wraps everywhere else: <c>driver.Name = name;</c> and <c>DriverName n = driver.Name;</c> convert
///         either way, <c>driver.Name == name</c> compares the values, a query reads it as the column of the value
///         (<c>Where(d =&gt; d.Name == name)</c>, <c>OrderBy(d =&gt; d.Name)</c>, <c>d.Name.Contains("ko")</c> on a text), a form
///         binds it as the value — the same field and the same rules — the read face holds the value itself, and JSON writes
///         the value. The column is the value's: switching a property from <c>DriverName</c> to <c>Unique&lt;DriverName&gt;</c>
///         adds the index and changes no column.
///     </para>
///     <para>
///         <c>Unique&lt;CardNumber, Tenant&gt;?</c> is optional, and a row holding none never clashes. The rest of the key is said
///         by the type arguments, each an aggregate the row names: its tenant (<c>Tenant</c>, the type its
///         <c>IBelongsTo&lt;TTenant&gt;</c> names — on a child, its root's), the parent of a child
///         (<c>Unique&lt;PistolNumber, Pump&gt;</c> is unique within its pump), an aggregate it references
///         (<c>Unique&lt;InvoiceNumber, Provider, Country, Tenant&gt;</c>) — or a condition, an
///         <see cref="UniqueWhen{TAggregate}" /> (<c>Unique&lt;CompanyId, WaitingForDistribution, Tenant&gt;</c> only among the rows
///         it keeps). With no tenant among them the value is unique across every tenant, as a sign-in name is.
///     </para>
///     <para>
///         The message is built from the [Display] names of the property and its type, through the strings catalog's
///         <c>ValidationNameTaken</c> ("Ilyen néven már létezik tartály.") or <c>ValidationValueTaken</c>; the type carries
///         no sentence.
///     </para>
///     <para>
///         A value object may derive from it to carry its rule wherever it is held:
///         <c>public sealed partial record VehiclePlate : Unique&lt;PlateNumber, Tenant&gt;;</c>, and with a condition of its
///         own, <c>protected override Expression&lt;Func&lt;QueuedFile, bool&gt;&gt; When =&gt; p =&gt; …;</c> — the generator writes its
///         constructor and its conversion. Two values are equal when they are of the same type and wrap the same value;
///         <c>unique == value</c> compares the value.
///     </para>
/// </remarks>
/// <typeparam name="T">The value: a value object, a typed id, or a plain value.</typeparam>
[JsonConverter(typeof(UniqueJsonConverterFactory))]
public record Unique<T> : IUnique
    where T : notnull
{
    /// <summary>Wraps <paramref name="value" />.</summary>
    /// <param name="value">The value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value" /> is null.</exception>
    public Unique(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
    }

    /// <summary>The value it wraps.</summary>
    public T Value { get; }

    object IUnique.Value => Value;

    /// <summary>
    ///     The rows the index holds, for a value object derived from this one: <c>p =&gt; p.State == Waiting</c> over the
    ///     aggregate it is held by; null for every row. Read by the build where it is written, never called.
    /// </summary>
    protected virtual LambdaExpression? When => null;

#pragma warning disable S3875 // == is the value's: a unique value IS its value everywhere (the query, the form, the JSON)
    /// <summary>Whether <paramref name="left" /> holds <paramref name="right" />: <c>driver.Name == name</c>.</summary>
    /// <param name="left">The unique value, or null.</param>
    /// <param name="right">The value, or null.</param>
    /// <returns>Whether both are null, or the value equals.</returns>
    public static bool operator ==(Unique<T>? left, T? right) =>
        left is null ? right is null : right is not null && EqualityComparer<T>.Default.Equals(left.Value, right);

    /// <summary>Whether <paramref name="left" /> does not hold <paramref name="right" />.</summary>
    /// <param name="left">The unique value, or null.</param>
    /// <param name="right">The value, or null.</param>
    /// <returns>The opposite of <c>==</c>.</returns>
    public static bool operator !=(Unique<T>? left, T? right) => !(left == right);

    /// <summary>Whether <paramref name="right" /> holds <paramref name="left" />: <c>name == driver.Name</c>.</summary>
    /// <param name="left">The value, or null.</param>
    /// <param name="right">The unique value, or null.</param>
    /// <returns>Whether both are null, or the value equals.</returns>
    public static bool operator ==(T? left, Unique<T>? right) => right == left;

    /// <summary>Whether <paramref name="right" /> does not hold <paramref name="left" />.</summary>
    /// <param name="left">The value, or null.</param>
    /// <param name="right">The unique value, or null.</param>
    /// <returns>The opposite of <c>==</c>.</returns>
    public static bool operator !=(T? left, Unique<T>? right) => !(right == left);
#pragma warning restore S3875

    /// <summary>The value: <c>DriverName name = driver.Name;</c> — null for none.</summary>
    /// <param name="unique">The unique value.</param>
#pragma warning disable CA2225 // the named alternate is the Value property, as BelongsTo's is its id
    [return: NotNullIfNotNull(nameof(unique))]
    public static implicit operator T?(Unique<T>? unique) => unique is null ? default : unique.Value;

    /// <summary>The value, wrapped: <c>driver.Name = name;</c> — null for none.</summary>
    /// <param name="value">The value.</param>
    [return: NotNullIfNotNull(nameof(value))]
    public static implicit operator Unique<T>?(T? value) => value is null ? null : new Unique<T>(value);
#pragma warning restore CA2225

    /// <inheritdoc />
    public sealed override string ToString() => Value.ToString() ?? string.Empty;
}
