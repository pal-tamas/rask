using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>
///     What a <c>public HasMany&lt;Transaction&gt; Transactions { get; } = [];</c> of another aggregate declares: the
///     dependents of the aggregate it is on — the <c>Transaction</c>s whose <c>BelongsTo&lt;TransactionFile&gt;</c> names it.
/// </summary>
internal static class DependentsShape
{
    /// <summary>The aggregate <paramref name="type" /> holds as dependents — <c>Transaction</c> of <c>HasMany&lt;Transaction&gt;</c> — or null.</summary>
    public static INamedTypeSymbol? DependentOf(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "HasMany", TypeArguments.Length: 1 } named &&
        string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal) &&
        named.TypeArguments[0] is INamedTypeSymbol dependent &&
        AggregateShape.IsAggregate(dependent)
            ? dependent
            : null;

    /// <summary>The references of <paramref name="dependent" /> that name <paramref name="parent" />: its <c>BelongsTo&lt;Parent&gt;</c>.</summary>
    public static List<IPropertySymbol> BacksOf(INamedTypeSymbol dependent, INamedTypeSymbol parent) =>
        [.. BelongsToShape.Of(dependent).Where(p => !BelongsToShape.IsComputed(p) && BelongsToShape.TargetOf(p.Type) is { } target && Names(parent, target))];

    /// <summary>Why <paramref name="property" /> cannot hold <paramref name="dependent" />s, one sentence each — none when it can.</summary>
    public static IEnumerable<string> ProblemsOf(IPropertySymbol property, INamedTypeSymbol dependent)
    {
        var parent = property.ContainingType;
        if (!AggregateShape.IsAggregate(parent))
        {
            yield return $"{parent.Name} is a child, and only an aggregate holds dependents — declare it on the aggregate {parent.Name} is part of, " +
                         $"or let each '{dependent.Name}' hold {parent.Name}'s id";
            yield break;
        }

        var backs = BacksOf(dependent, parent);
        if (backs.Count == 0)
        {
            yield return $"'{dependent.Name}' names no {parent.Name} — declare 'public BelongsTo<{parent.Name}>? {parent.Name} {{ get; private set; }}' " +
                         $"on {dependent.Name}, the column each {dependent.Name} names the {parent.Name} it belongs to by";
        }
        else if (backs.Count > 1)
        {
            yield return $"'{dependent.Name}' names {parent.Name} {backs.Count} times ({string.Join(", ", backs.Select(static b => b.Name))}), " +
                         $"so which of them makes it {parent.Name}'s is not said — keep one BelongsTo<{parent.Name}>";
        }

        if (AggregateShape.IsDeletable(parent) && !AggregateShape.IsDeletable(dependent))
        {
            yield return $"'{dependent.Name}' is never deleted, and deleting {parent.Name} deletes its dependents — say IDeletable on {dependent.Name}";
        }
        else if (AggregateShape.IsDeletable(parent) && !AggregateShape.SoftDeletes(parent) && AggregateShape.SoftDeletes(dependent))
        {
            yield return $"'{dependent.Name}' soft-deletes and keeps its row, which still names {parent.Name}, so {parent.Name} could never " +
                         $"be deleted for real — say ISoftDeletes on {parent.Name} too, or IDeletable on {dependent.Name}";
        }

        if (property.IsStatic || property.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal) ||
            !AggregateShape.IsWritableAggregate(parent) || !AggregateShape.IsNameableFromGeneratedCode(dependent))
        {
            yield return $"Rask's generated code cannot reach it — declare it 'public HasMany<{dependent.Name}> {property.Name} {{ get; }} = [];' " +
                         $"on {parent.Name}, both aggregates public or internal and not nested in a private type";
        }
    }

    // A reference to the parent, or to a base of it the parent's rows are.
    private static bool Names(INamedTypeSymbol parent, INamedTypeSymbol target)
    {
        for (var type = parent; type is not null; type = type.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(type, target))
            {
                return true;
            }
        }

        return false;
    }
}
