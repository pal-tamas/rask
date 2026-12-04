using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;

namespace Rask.Core.Authorization;

/// <summary>
///     What each write of each aggregate asks, by its name — <c>Mark</c>, <c>Create</c>, <c>Delete</c> — as the
///     aggregate's <c>[Authorize]</c> says it, told at start-up by the code generated beside its entries. The writes
///     ask their rule from here, and so do <c>Authorize(product, nameof(Product.Mark))[…]</c> and
///     <c>IsAuthorized</c>: one rule, read by both.
/// </summary>
internal static class OperationRules
{
    private static readonly ConcurrentDictionary<Type, IReadOnlyDictionary<string, IAuthorizeData[]>> Declared = new();

    /// <summary>Records <paramref name="aggregate" />'s rules, each write's effective one under its name.</summary>
    public static void Declare(Type aggregate, IReadOnlyDictionary<string, IAuthorizeData[]> rules) => Declared[aggregate] = rules;

    /// <summary>The rule of <paramref name="operation" /> of <paramref name="aggregate" />, when it is told.</summary>
    public static bool TryGet(Type aggregate, string operation, out IAuthorizeData[] rule)
    {
        if (Declared.TryGetValue(aggregate, out var rules) && rules.TryGetValue(operation, out var found))
        {
            rule = found;
            return true;
        }

        rule = [];
        return false;
    }

    /// <summary>
    ///     The rule of <paramref name="operation" />: nothing for an aggregate that told none — every write of it is open —
    ///     or a refusal naming its writes when it has none of that name.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="aggregate" /> has no write named <paramref name="operation" />.</exception>
    public static IAuthorizeData[] Of(Type aggregate, string operation)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        if (!Declared.TryGetValue(aggregate, out var rules))
        {
            return [];
        }

        return rules.TryGetValue(operation, out var rule)
            ? rule
            : throw new ArgumentException(
                $"{aggregate.Name} has no write named '{operation}'; its writes are {string.Join(", ", rules.Keys.Order(StringComparer.Ordinal))}.",
                nameof(operation));
    }
}
