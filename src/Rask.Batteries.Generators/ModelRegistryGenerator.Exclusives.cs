using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// Each exclusive range — a range value object saying IExclusive<…> of itself: the declaration of its rule — the tenant,
// the aggregates and the row's own values the type arguments name, the range's IExclusiveWhen condition — which the
// runtime resolves to columns once the model holds every relationship (ExclusiveRanges). A type argument this cannot
// read is left out here and reported by RASK323/RASK324.
public sealed partial class ModelRegistryGenerator
{
    private static EquatableArray<ExclusiveSpec> ExclusivesOf(INamedTypeSymbol entity)
    {
        var specs = new List<ExclusiveSpec>();
        foreach (var property in GeneratedModelShape.Properties(entity).Where(static p =>
                     !p.IsStatic && !p.IsIndexer && p.GetMethod is not null && p.DeclaredAccessibility == Accessibility.Public))
        {
            if (ExclusiveShape.UseOf(property.Type) is not { } use || !ExclusiveShape.IsRange(use.Declared))
            {
                continue;
            }

            var tenant = false;
            var by = new List<string>();
            var values = new List<string>();
            foreach (var argument in use.Scope)
            {
                var part = ExclusiveShape.PartOf(entity, argument);
                if (part.Kind == UniquePartKind.Tenant)
                {
                    tenant = true;
                }
                else if (part.Kind == UniquePartKind.Aggregate)
                {
                    by.Add(part.Type!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
                }
                else if (part.Kind == UniquePartKind.Value && ExclusiveShape.ValueProperties(entity, part.Type!) is { Count: 1 } held)
                {
                    values.Add(held[0]);
                }
            }

            // A condition holds only on the entity it reads (RASK327 says so of any other).
            string? rows = null;
            string? condition = null;
            if (use.When is { } over && SymbolEqualityComparer.Default.Equals(over, entity))
            {
                condition = use.Declared.Name + ".When";
                rows = use.Declared.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + ".When";
            }

            specs.Add(new ExclusiveSpec(
                property.Name, tenant, new EquatableArray<string>([.. by]), new EquatableArray<string>([.. values]), rows, condition));
        }

        return new EquatableArray<ExclusiveSpec>([.. specs]);
    }

    private static void EmitExclusives(StringBuilder source, string receiver, EquatableArray<ExclusiveSpec> exclusives)
    {
        foreach (var exclusive in exclusives)
        {
            source.Append("        global::Rask.Data.ExclusiveRanges.Declare(").Append(receiver).Append(", ")
                .Append(CodeText.Literal(exclusive.Property)).Append(", ")
                .Append(exclusive.Tenant ? "true" : "false").Append(", new global::System.Type[] { ")
                .Append(string.Join(", ", exclusive.By.Select(static b => "typeof(" + b + ")"))).Append(" }, new string[] { ")
                .Append(string.Join(", ", exclusive.Values.Select(CodeText.Literal))).Append(" }, ")
                .Append(exclusive.Rows ?? "null").Append(", ").Append(exclusive.Condition is { } c ? CodeText.Literal(c) : "null").AppendLine(");");
        }
    }

    // One exclusive range, as the registry declares it. Rows is the code that reads its condition, Condition its name.
    private readonly record struct ExclusiveSpec(
        string Property,
        bool Tenant,
        EquatableArray<string> By,
        EquatableArray<string> Values,
        string? Rows,
        string? Condition);
}
