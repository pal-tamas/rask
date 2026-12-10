using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// Each unique property — a Unique<T, …> wrapper, or a value object saying IUnique<…> of itself: the wrapper's column (the
// value's), and the declaration of its index — the tenant, the aggregates the type arguments name, the value's
// IUniqueWhen condition — which the runtime makes once the model holds every relationship (UniqueIndexes). A type argument this cannot read is left out here and reported by RASK323/RASK324.
public sealed partial class ModelRegistryGenerator
{
    private const string DisplayAttribute = "System.ComponentModel.DataAnnotations.DisplayAttribute";

    private static EquatableArray<UniqueSpec> UniquesOf(INamedTypeSymbol entity)
    {
        var specs = new List<UniqueSpec>();
        foreach (var property in GeneratedModelShape.Properties(entity).Where(static p =>
                     !p.IsStatic && !p.IsIndexer && p.GetMethod is not null && p.DeclaredAccessibility == Accessibility.Public))
        {
            if (UniqueShape.UseOf(property.Type) is not { } use || Column(use.Value) is not var (kind, held, heldType, facets))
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

            specs.Add(new UniqueSpec(
                property.Name,
                use.Wrapped ? property.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) : null,
                use.Value.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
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
            if (unique.Declared is not null)
            {
                MapWrapped(source, receiver, unique);
            }

            source.Append("        global::Rask.Data.UniqueIndexes.Declare(").Append(receiver).Append(", ")
                .Append(CodeText.Literal(unique.Property)).Append(", ").Append(CodeText.LiteralOrNull(unique.Display)).Append(", ")
                .Append(unique.Tenant ? "true" : "false").Append(", new global::System.Type[] { ")
                .Append(string.Join(", ", unique.By.Select(static b => "typeof(" + b + ")"))).Append(" }, ")
                .Append(unique.Rows ?? "null").Append(", ").Append(unique.Condition is { } c ? CodeText.Literal(c) : "null").AppendLine(");");
        }
    }

    // A Unique<T> wrapper is stored as the column of the value it wraps.
    private static void MapWrapped(StringBuilder source, string receiver, UniqueSpec unique)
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
    }

    private enum UniqueColumnKind
    {
        ValueObject,
        Plain,
    }

    // One Unique<T, …> property, as the registry maps it. Rows is the code that reads its condition, Condition its name.
    private readonly record struct UniqueSpec(
        string Property,
        string? Declared,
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
