using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// Each Unique<T, …> property: the column of the value it wraps, and the declaration of its index — the tenant, the aggregates
// the type arguments name, the condition — which the runtime makes once the model holds every relationship
// (UniqueIndexes). A type argument this cannot read is left out here and reported by RASK323/RASK324.
public sealed partial class ModelRegistryGenerator
{
    private const string DisplayAttribute = "System.ComponentModel.DataAnnotations.DisplayAttribute";

    private static EquatableArray<UniqueSpec> UniquesOf(INamedTypeSymbol entity)
    {
        var specs = new List<UniqueSpec>();
        foreach (var property in GeneratedModelShape.Properties(entity).Where(static p =>
                     !p.IsStatic && !p.IsIndexer && p.GetMethod is not null && p.DeclaredAccessibility == Accessibility.Public))
        {
            if (UniqueShape.Of(property.Type) is not { } unique || Column(unique.TypeArguments[0]) is not var (kind, held, heldType, facets))
            {
                continue;
            }

            var tenant = false;
            var by = new List<string>();
            string? rows = null;
            string? condition = null;
            foreach (var argument in unique.TypeArguments.Skip(1))
            {
                var part = UniqueShape.PartOf(entity, argument);
                switch (part.Kind)
                {
                    case UniquePartKind.Tenant:
                        tenant = true;
                        break;
                    case UniquePartKind.Aggregate:
                        by.Add(part.Type!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
                        break;
                    case UniquePartKind.Condition when SymbolEqualityComparer.Default.Equals(part.Type, entity):
                        condition = argument.Name;
                        rows = "new " + argument.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "().Rows";
                        break;
                }
            }

            var declared = property.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
            if (UniqueShape.DerivedOf(declared) is { } derived && UniqueValueGenerator.WhenOf(derived) is { } when &&
                SymbolEqualityComparer.Default.Equals(when, entity))
            {
                condition = derived.Name + ".When";
                rows = derived.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "." + UniqueValueGenerator.WhenAccessor;
            }

            specs.Add(new UniqueSpec(
                property.Name,
                declared.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                unique.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                kind,
                held,
                heldType,
                facets,
                DisplayOf(property),
                tenant,
                new EquatableArray<string>([.. by]),
                rows,
                condition));
        }

        return new EquatableArray<UniqueSpec>([.. specs]);
    }

    // How the value is stored: a value object (a typed id among them) as its one value, a plain value as itself. Null for
    // any other, which RASK323 reports.
    private static (UniqueColumnKind Kind, string? Held, string? HeldType, string? Facets)? Column(ITypeSymbol value)
    {
        if (value is INamedTypeSymbol named && AggregateShape.IsValueObjectType(named) && AggregateShape.HoldsOneValue(named) &&
            !string.Equals(AggregateShape.DeclaredValueBaseOf(named), "Moment", StringComparison.Ordinal))
        {
            var stored = AggregateShape.StoredProperties(named).First();
            var name = named.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            return (UniqueColumnKind.ValueObject, stored.Name, stored.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), FacetsOf(named, name));
        }

        return value.SpecialType != SpecialType.None || value.TypeKind == TypeKind.Enum ||
               (value.ContainingNamespace?.ToDisplayString() is "System" && value.IsValueType)
            ? (UniqueColumnKind.Plain, null, null, null)
            : null;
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
            source.Append("        global::Rask.Data.ValueObjectColumn.MapUnique<").Append(unique.Declared).Append(", ").Append(unique.Value);
            if (unique.Kind == UniqueColumnKind.ValueObject)
            {
                source.Append(", ").Append(unique.HeldType).Append(">(").Append(receiver).Append(".Property(x => x.").Append(unique.Property)
                    .Append("), (").Append(unique.Value).Append(" v) => v.").Append(unique.Held).Append(", ")
                    .Append(unique.Facets ?? "default").AppendLine(");");
            }
            else
            {
                source.Append(">(").Append(receiver).Append(".Property(x => x.").Append(unique.Property).AppendLine("));");
            }

            source.Append("        global::Rask.Data.UniqueIndexes.Declare(").Append(receiver).Append(", ")
                .Append(CodeText.Literal(unique.Property)).Append(", ").Append(CodeText.LiteralOrNull(unique.Display)).Append(", ")
                .Append(unique.Tenant ? "true" : "false").Append(", new global::System.Type[] { ")
                .Append(string.Join(", ", unique.By.Select(static b => "typeof(" + b + ")"))).Append(" }, ")
                .Append(unique.Rows ?? "null").Append(", ").Append(unique.Condition is { } c ? CodeText.Literal(c) : "null").AppendLine(");");
        }
    }

    private enum UniqueColumnKind
    {
        ValueObject,
        Plain,
    }

    // One Unique<T, …> property, as the registry maps it. Rows is the code that reads its condition, Condition its name.
    private readonly record struct UniqueSpec(
        string Property,
        string Declared,
        string Value,
        UniqueColumnKind Kind,
        string? Held,
        string? HeldType,
        string? Facets,
        string? Display,
        bool Tenant,
        EquatableArray<string> By,
        string? Rows,
        string? Condition);
}
