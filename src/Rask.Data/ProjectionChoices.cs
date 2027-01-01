using System.Diagnostics.CodeAnalysis;

namespace Rask.Data;

/// <summary>The values a projection reads as what a picker offers: <c>Invoice.Select(i =&gt; i.Country).Distinct().Choices()</c>.</summary>
public static class ProjectionChoices
{
    /// <summary>
    ///     The values the rows hold as a picker's choices, each once, by its name in the reader's language and in that language's order: a filter
    ///     offers the countries there are invoices from, <c>FilterBy.Bind(() =&gt; Country).Items(Invoice.Select(i =&gt; i.Country).Distinct().Choices())</c>.
    /// </summary>
    /// <remarks>
    ///     A country and a currency are named, an enum's member by its <c>[Display]</c>, anything else is written as the reader's language writes it. What
    ///     is typed is looked for in those words, case and accents aside. Null is no choice. A value the picker holds is named whether or not a row
    ///     still has it.
    /// </remarks>
    /// <typeparam name="TEntity">The rows read.</typeparam>
    /// <typeparam name="TValue">The values.</typeparam>
    /// <param name="values">The projection to them.</param>
    /// <returns>The source, which reads nothing until it is asked.</returns>
    public static IChoiceSource<TValue> Choices<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] TValue>(
        this Projection<TEntity, TValue> values)
        where TEntity : class
        where TValue : class?
    {
        ArgumentNullException.ThrowIfNull(values);
        return new ValueChoices<TValue>(values, async token => [.. (await values.List(token).ConfigureAwait(false)).OfType<TValue>()]);
    }

    /// <inheritdoc cref="Choices{TEntity, TValue}(Projection{TEntity, TValue})" />
    public static IChoiceSource<TValue> Choices<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] TValue>(
        this Projection<TEntity, TValue?> values)
        where TEntity : class
        where TValue : struct
    {
        ArgumentNullException.ThrowIfNull(values);
        return new ValueChoices<TValue>(values, async token => [.. (await values.List(token).ConfigureAwait(false)).OfType<TValue>()]);
    }
}
