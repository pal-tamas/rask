using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// Each unique property — a value object saying Unique<…> of itself: the declaration of its index — the tenant, the aggregates the type arguments name, the value's
// UniqueWhen condition, its UniqueRefused sentence (of the holding row's read face, for UniqueRefused<THolder>) — which the runtime makes once the model holds every relationship (UniqueIndexes). A type argument this cannot read is left out here and reported by RASK323/RASK324.
public sealed partial class ModelRegistryGenerator
{
    private const string DisplayAttribute = "System.ComponentModel.DataAnnotations.DisplayAttribute";

    private static EquatableArray<UniqueSpec> UniquesOf(INamedTypeSymbol entity)
    {
        var specs = new List<UniqueSpec>();
        foreach (var property in GeneratedModelShape.Properties(entity).Where(static p =>
                     !p.IsStatic && !p.IsIndexer && p.GetMethod is not null && p.DeclaredAccessibility == Accessibility.Public))
        {
            if (UniqueShape.UseOf(property.Type) is not { } use || !UniqueShape.StoredAsOneColumn(use.Declared))
            {
                continue;
            }

            var tenant = false;
            var by = new List<string>();
            foreach (var argument in use.Scope)
            {
                var part = UniqueShape.PartOf(entity, argument);
                if (part.Kind == UniquePartKind.Tenant)
                {
                    tenant = true;
                }
                else if (part.Kind == UniquePartKind.Aggregate)
                {
                    by.Add(part.Type!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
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

            var (refused, holder) = RefusedOf(entity, use.Declared);

            specs.Add(new UniqueSpec(
                property.Name,
                DisplayOf(property),
                tenant,
                new EquatableArray<string>([.. by]),
                rows,
                condition,
                refused,
                holder));
        }

        return new EquatableArray<UniqueSpec>([.. specs]);
    }

    // The app's own sentence, read as each refusal is made (so it follows the culture) — of the row holding the value,
    // when it names one: the entity's own read face only (RASK327 says so of any other). Null for the catalog's.
    private static (string? Refused, string? Holder) RefusedOf(INamedTypeSymbol entity, INamedTypeSymbol declared)
    {
        var value = declared.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        if (UniqueShape.SaysRefused(declared))
        {
            return ("() => " + value + ".Refused", null);
        }

        return UniqueShape.RefusedHolderOf(declared) is { } face && UniqueShape.IsReadFaceOf(face, entity)
            ? ("static holder => " + value + ".Refused(holder)", ReadFaceName.Fqn(entity))
            : (null, null);
    }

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
            source.Append("        global::Rask.Data.UniqueIndexes.Declare")
                .Append(unique.Holder is { } holder ? "<" + holder + ">" : "").Append('(').Append(receiver).Append(", ")
                .Append(CodeText.Literal(unique.Property)).Append(", ").Append(CodeText.LiteralOrNull(unique.Display)).Append(", ")
                .Append(unique.Tenant ? "true" : "false").Append(", new global::System.Type[] { ")
                .Append(string.Join(", ", unique.By.Select(static b => "typeof(" + b + ")"))).Append(" }, ")
                .Append(unique.Rows ?? "null").Append(", ").Append(unique.Condition is { } c ? CodeText.Literal(c) : "null")
                .Append(unique.Sentence is { } r ? ", " + r : "").AppendLine(");");
        }
    }

    // One unique property, as the registry declares it. Rows is the code that reads its condition, Condition its name.
    private readonly record struct UniqueSpec(
        string Property,
        string? Display,
        bool Tenant,
        EquatableArray<string> By,
        string? Rows,
        string? Condition,
        string? Sentence,
        string? Holder);
}
