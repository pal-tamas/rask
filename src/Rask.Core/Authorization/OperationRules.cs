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

    /// <summary>The rule of <paramref name="operation" />, or a refusal naming what is known.</summary>
    /// <exception cref="ArgumentException"><paramref name="aggregate" /> has no write named <paramref name="operation" />.</exception>
    public static IAuthorizeData[] Of(Type aggregate, string operation)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        if (TryGet(aggregate, operation, out var rule))
        {
            return rule;
        }

        var known = Declared.TryGetValue(aggregate, out var rules) ? string.Join(", ", rules.Keys.Order(StringComparer.Ordinal)) : null;
        throw new ArgumentException(
            known is null
                ? $"{aggregate.Name} is no aggregate with generated writes, so it has no operation '{operation}' to authorize."
                : $"{aggregate.Name} has no write named '{operation}'; its writes are {known}.",
            nameof(operation));
    }
}
