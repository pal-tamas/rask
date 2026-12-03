using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace Rask.Data;

/// <summary>
///     The <c>Problem.When(…)</c> rules of an aggregate whose <c>DeletionRules()</c> is nothing else, as predicates over its
///     rows: what the delete of a parent asks of all its dependents of the type in one query.
/// </summary>
/// <typeparam name="T">The dependent aggregate.</typeparam>
internal static class QueryShapedDeletion<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>
    where T : class
{
    // Read once per process: the rules are statements of the type, and say the same of every row.
    private static IReadOnlyList<QueryShapedRule<T>>? _rules;

    /// <summary>
    ///     The rules, read off a blank <typeparamref name="T" /> — its <c>DeletionRules()</c> builds the conditions and the
    ///     words without reading a member of it, which the generator proved before registering the type.
    /// </summary>
    internal static async Task<IReadOnlyList<QueryShapedRule<T>>> RulesAsync(CancellationToken cancellationToken)
    {
        if (_rules is { } known)
        {
            return known;
        }

        var blank = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
        var row = Expression.Parameter(typeof(T), "row");
        List<QueryShapedRule<T>> rules = [];
        await foreach (var problem in GeneratedDomainRules.DeletionRulesOf(blank).WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            var condition = problem.Condition ?? throw new InvalidOperationException(
                $"{typeof(T).Name}.DeletionRules() said '{problem.Message}' without a condition, though it was registered as Problem.When(…) only.");
            rules.Add(new QueryShapedRule<T>(RefusalCondition.Over(condition, blank, row), problem.Message));
        }

        return _rules = rules;
    }

    /// <summary>The rows any of <paramref name="rules" /> refuses: their conditions OR'd, over their one parameter.</summary>
    internal static Expression<Func<T, bool>> AnyOf(IReadOnlyList<QueryShapedRule<T>> rules) =>
        rules.Count == 1
            ? rules[0].Refused
            : Expression.Lambda<Func<T, bool>>(
                rules.Skip(1).Aggregate(rules[0].Refused.Body, static (any, rule) => Expression.OrElse(any, rule.Refused.Body)),
                rules[0].Refused.Parameters);
}
