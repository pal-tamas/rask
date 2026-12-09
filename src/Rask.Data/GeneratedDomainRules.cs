using System.Collections.Concurrent;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace Rask.Data;

/// <summary>
///     What each aggregate and entity is asked before a save writes it: the validation attributes on its properties,
///     the attributes on its type, and its own <c>Rules()</c>, <c>ChangeRules()</c> and <c>DeletionRules()</c>.
/// </summary>
/// <remarks>
///     <para>
///         Filled by a generated <c>[ModuleInitializer]</c> per assembly, so nothing is found by reflection and the
///         trimmer cannot remove a rule. Not an API to write against: declare the attribute or the method, and every
///         save asks it (<see cref="DomainValidation" />).
///     </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedDomainRules
{
    private static readonly ConcurrentDictionary<Type, DomainRules> ByType = new();

    // The aggregates whose DeletionRules() the generator proved say nothing but Problem.When(…): asked set-based.
    private static readonly ConcurrentDictionary<Type, bool> QueryShapedDeletions = new();

    // The entities that override ChangeRules(): asked when a save changes a stored one.
    private static readonly ConcurrentDictionary<Type, bool> ChangeRuled = new();

    // Read on every save: a process whose entities declare nothing pays one field read for this whole feature.
    private static volatile bool _any;

    /// <summary>Whether any entity in the process has a rule to ask.</summary>
    internal static bool Any => _any;

    /// <summary>Registers what <typeparamref name="TEntity" /> is asked before a save writes it.</summary>
    /// <typeparam name="TEntity">The aggregate or entity.</typeparam>
    /// <param name="properties">Each property that carries a validation attribute.</param>
    /// <param name="typeChecks">The validation attributes on the type itself.</param>
    /// <param name="validate">Its <c>Rules()</c>, or <see langword="null" /> when it overrides none.</param>
    /// <param name="validateDelete">Its <c>DeletionRules()</c>, or <see langword="null" /> when it overrides none.</param>
    /// <param name="words">
    ///     How a built-in attribute's failure is worded in the reader's language — Rask.Core's catalog, where the app
    ///     has it — or <see langword="null" /> for .NET's own text: what the generated <c>Create(model)</c> words it with.
    /// </param>
    public static void Add<TEntity>(
        IReadOnlyList<CheckedProperty> properties,
        IReadOnlyList<ValidationAttribute> typeChecks,
        Func<TEntity, IAsyncEnumerable<Problem>>? validate,
        Func<TEntity, IAsyncEnumerable<Problem>>? validateDelete,
        Func<ValidationAttribute, object?, string, string>? words)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(typeChecks);

        ByType[typeof(TEntity)] = new DomainRules(
            properties,
            typeChecks,
            validate is null ? null : entity => validate((TEntity)entity),
            validateDelete is null ? null : entity => validateDelete((TEntity)entity),
            words);
        _any = true;
    }

    /// <summary>
    ///     Records that <typeparamref name="TAggregate" />'s <c>DeletionRules()</c> is nothing but
    ///     <c>yield return Problem.When(() =&gt; …, "…");</c> statements, which the generator proved: the delete of a parent
    ///     holding it as a dependent asks every such row in one query instead of loading each.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate.</typeparam>
    public static void QueryShapedDeletionRules<TAggregate>()
        where TAggregate : class =>
        QueryShapedDeletions[typeof(TAggregate)] = true;

    /// <summary>
    ///     Records that <typeparamref name="TEntity" /> overrides <c>ChangeRules()</c>: a save that changes a stored one asks
    ///     them, after its <c>Rules()</c>.
    /// </summary>
    /// <typeparam name="TEntity">The aggregate or entity.</typeparam>
    public static void AsksChangeRules<TEntity>()
        where TEntity : class
    {
        ChangeRuled[typeof(TEntity)] = true;
        _any = true;
    }

    /// <summary>What <paramref name="entity" />'s own <c>Rules()</c> yields: the generated registration's call of it.</summary>
    /// <param name="entity">An entity.</param>
    /// <returns>Its problems.</returns>
    public static IAsyncEnumerable<Problem> RulesOf(object entity) =>
        entity is IRuled ruled ? ruled.Rules() : throw new ArgumentException($"{entity?.GetType().Name} is no Rask entity.", nameof(entity));

    /// <summary>What <paramref name="aggregate" />'s own <c>DeletionRules()</c> yields: the generated registration's call of it.</summary>
    /// <param name="aggregate">An aggregate or a child entity.</param>
    /// <returns>Why it may not go.</returns>
    public static IAsyncEnumerable<Problem> DeletionRulesOf(object aggregate) =>
        aggregate is IDeletionRuled ruled ? ruled.DeletionRules() : throw new ArgumentException($"{aggregate?.GetType().Name} is no Rask entity.", nameof(aggregate));

    /// <summary>Whether <paramref name="type" /> overrides <c>ChangeRules()</c>.</summary>
    internal static bool HasChangeRules(Type type) => ChangeRuled.ContainsKey(type);

    /// <summary>Whether <paramref name="type" />'s <c>DeletionRules()</c> is only <c>Problem.When(…)</c> statements.</summary>
    internal static bool HasQueryShapedDeletionRules(Type type) => QueryShapedDeletions.ContainsKey(type);

    /// <summary>What <paramref name="type" /> is asked, or null when it declares nothing.</summary>
    internal static DomainRules? Of(Type type) => ByType.GetValueOrDefault(type);
}
