using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// Each unique property — a value object saying Unique<…> of itself: the declaration of its index — the tenant, the aggregates the type arguments name, the value's
// UniqueWhen condition — which the runtime makes once the model holds every relationship (UniqueIndexes). A type argument this cannot read is left out here and reported by RASK323/RASK324.
public sealed partial class ModelRegistryGenerator
{
    private const string DisplayAttribute = "System.ComponentModel.DataAnnotations.DisplayAttribute";

    private static EquatableArray<UniqueSpec> UniquesOf(INamedTypeSymbol entity)
    {
        var specs = new List<UniqueSpec>();
        foreach (var property in GeneratedModelShape.Properties(entity).Where(static p =>
                     !p.IsStatic && !p.IsIndexer && p.GetMethod is not null && p.DeclaredAccessibility == Accessibility.Public))
        {
            if (UniqueShape.UseOf(property.Type) is not { } use || !UniqueShape.StoredAsColumns(use.Declared))
            {
                continue;
            }

            specs.Add(new UniqueSpec(
                property.Name,
                DisplayOf(property),
                new EquatableArray<string>([.. UniqueShape.MembersOf(use.Declared) ?? []]),
                WithinOf(entity, use),
                RowsOf(entity, use),
                ConditionOf(entity, use)));
        }

        // The row itself: an entity saying Unique<…> of itself is one row per what its type arguments name.
        if (UniqueShape.RowUseOf(entity) is { Scope.Length: > 0 } row)
        {
            specs.Add(new UniqueSpec(null, null, new EquatableArray<string>([]), WithinOf(entity, row), RowsOf(entity, row), ConditionOf(entity, row)));
        }

        return new EquatableArray<UniqueSpec>([.. specs]);
    }

    // The rest of the key, in the order the type arguments are written: the tenant, or an aggregate the row names.
    private static EquatableArray<string> WithinOf(INamedTypeSymbol entity, UniqueUse use)
    {
        var within = new List<string>();
        foreach (var argument in use.Scope)
        {
            var part = UniqueShape.PartOf(entity, argument);
            if (part.Kind == UniquePartKind.Tenant)
            {
                within.Add(TenantPart);
            }
            else if (part.Kind == UniquePartKind.Aggregate)
            {
                within.Add(part.Type!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
            }
        }

        return new EquatableArray<string>([.. within]);
    }

    // A condition holds only on the entity it reads (RASK327 says so of any other).
    private static string? RowsOf(INamedTypeSymbol entity, UniqueUse use) =>
        use.When is { } over && SymbolEqualityComparer.Default.Equals(over, entity)
            ? use.Declared.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + ".When"
            : null;

    private static string? ConditionOf(INamedTypeSymbol entity, UniqueUse use) =>
        use.When is { } over && SymbolEqualityComparer.Default.Equals(over, entity) ? use.Declared.Name + ".When" : null;

    private static string? DisplayOf(IPropertySymbol property) =>
        property.GetAttributes()
            .Where(static a => string.Equals(a.AttributeClass?.ToDisplayString(), DisplayAttribute, StringComparison.Ordinal))
            .SelectMany(static a => a.NamedArguments)
            .Where(static n => string.Equals(n.Key, "Name", StringComparison.Ordinal) && n.Value.Value is string { Length: > 0 })
            .Select(static n => (string)n.Value.Value!)
            .FirstOrDefault();

    private static void EmitUniques(StringBuilder source, string receiver, EquatableArray<UniqueSpec> uniques)
    {
        foreach (var unique in uniques)
        {
            source.Append("        global::Rask.Data.UniqueIndexes.Declare(").Append(receiver).Append(", ")
                .Append(CodeText.LiteralOrNull(unique.Property)).Append(", ").Append(CodeText.LiteralOrNull(unique.Display)).Append(", new string[] { ")
                .Append(string.Join(", ", unique.Members.Select(CodeText.Literal))).Append(" }, new global::System.Type[] { ")
                .Append(string.Join(", ", unique.Within.Select(static b => "typeof(" + b + ")"))).Append(" }, ")
                .Append(unique.Rows ?? "null").Append(", ").Append(unique.Condition is { } c ? CodeText.Literal(c) : "null").AppendLine(");");
        }
    }

    // The tenant's part of a key, as the runtime reads it.
    private const string TenantPart = "global::Rask.Data.ITenant";

    // One unique property — or the row itself, with no property — as the registry declares it: the value's members (none
    // for a value of one column), the rest of the key in the order written, Rows the code that reads its condition,
    // Condition its name.
    private readonly record struct UniqueSpec(
        string? Property,
        string? Display,
        EquatableArray<string> Members,
        EquatableArray<string> Within,
        string? Rows,
        string? Condition);
}
