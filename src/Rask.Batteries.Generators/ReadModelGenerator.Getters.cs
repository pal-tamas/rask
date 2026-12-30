using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

// The expression-bodied getters a query reads as their bodies: `public bool Counts => …` on the entity is the same getter
// on its read face, and both bodies are handed to Rask as the assembly loads, so `Fueling.Where(f => f.Counts)` and a
// filtered index's `Where(f => f.Counts)` are the body's SQL.
public sealed partial class ReadModelGenerator
{
    private static readonly SymbolDisplayFormat GetterTypeFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    // The entity's own getters and its bases', a derived one first: each one a query can hold. One it cannot is left off the
    // face, and RASK297 says why where a query reads it.
    private static EquatableArray<ReadGetter> GettersOf(INamedTypeSymbol entity, Compilation compilation, CancellationToken token)
    {
        if (!AggregateShape.IsNameableFromGeneratedCode(entity))
        {
            return new EquatableArray<ReadGetter>([]);
        }

        var getters = new List<ReadGetter>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var type = entity; type is not null && !IsRaskBase(type); type = type.BaseType)
        {
            foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
            {
                if (!seen.Add(property.Name) || !QueriedGetterBody.IsCandidate(property))
                {
                    continue;
                }

                var body = QueriedGetterBody.Of(property, entity, compilation, token);
                if (body.Problem is null)
                {
                    getters.Add(new ReadGetter(property.Name, property.Type.ToDisplayString(GetterTypeFormat), body.Write, body.Read, body.ReadOwn));
                }
            }
        }

        return new EquatableArray<ReadGetter>(getters);
    }

    // The getters the face carries: every one but a getter named as a member the face has already — a navigation
    // inferred from an id, a row pointing back — which only the entity's queries read.
    private static List<ReadGetter> FaceGetters(
        ReadShape shape,
        List<ReadNavigation> navigations,
        Dictionary<string, List<(string RootReadType, string Name)>> inverses,
        List<(string Name, string SourceReadType, string ForeignKey)>? reverses)
    {
        var taken = new HashSet<string>(StringComparer.Ordinal);
        taken.UnionWith(shape.Members.Select(static m => m.Name));
        taken.UnionWith(navigations.Select(static n => n.Name));
        taken.UnionWith(shape.Children.Select(static c => c.Name));
        taken.UnionWith(shape.ValueCollections.Select(static c => c.Name));
        taken.UnionWith(shape.Links.Select(static l => l.Name));
        taken.UnionWith(reverses?.Select(static r => r.Name) ?? []);
        if (inverses.TryGetValue(shape.FullyQualifiedName, out var roots))
        {
            taken.UnionWith(roots.Select(static r => r.Name));
        }

        return [.. shape.Getters.Where(g => !taken.Contains(g.Name))];
    }

    private static void AppendGetters(StringBuilder s, ReadShape shape, List<ReadGetter> getters)
    {
        if (getters.Count == 0)
        {
            return;
        }

        // The body as the entity wrote it, over the face's own members: a nullable warning in it is the entity's to say.
        s.AppendLine("#nullable disable warnings");
        foreach (var getter in getters)
        {
            s.Append("    /// <summary>The entity's <see cref=\"").Append(shape.SourceTypeName).Append('.').Append(getter.Name)
                .AppendLine("\" />, computed as there; a query reads it as its body.</summary>");
            s.AppendLine("    [global::System.Text.Json.Serialization.JsonIgnore]");
            s.Append("    public ").Append(getter.TypeName).Append(' ').Append(getter.Name).Append(" => ").Append(getter.ReadOwn).AppendLine(";");
            s.AppendLine();
        }

        s.AppendLine("#nullable restore warnings");
    }

    // Each body handed to Rask as the assembly loads: over the entity, and over the face where the face carries it.
    private static void AppendGetterBodies(StringBuilder s, ReadShape shape, List<ReadGetter> getters)
    {
        if (shape.Getters.Count == 0)
        {
            return;
        }

        const string Declare = "        global::Rask.Data.ConventionRegistry.DeclareGetter<";
        s.AppendLine();
        s.AppendLine("#nullable disable warnings");
        s.Append("file static class __").Append(shape.Name).AppendLine("Getters");
        s.AppendLine("{");
        s.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        s.AppendLine("    internal static void Register()");
        s.AppendLine("    {");
        foreach (var getter in shape.Getters)
        {
            s.Append(Declare).Append(shape.SourceTypeName).Append(", ").Append(getter.TypeName).Append(">(")
                .Append(CodeText.Literal(getter.Name)).Append(", ").Append(QueriedGetterBody.Row).Append(" => ").Append(getter.Write).AppendLine(");");
            if (getters.Contains(getter))
            {
                s.Append(Declare).Append(shape.FullyQualifiedName).Append(", ").Append(getter.TypeName).Append(">(")
                    .Append(CodeText.Literal(getter.Name)).Append(", ").Append(QueriedGetterBody.Row).Append(" => ").Append(getter.Read).AppendLine(");");
            }
        }

        s.AppendLine("    }");
        s.AppendLine("}");
        s.AppendLine("#nullable restore warnings");
    }

    private static bool IsRaskBase(INamedTypeSymbol type) =>
        type is { Name: "Entity" or "Aggregate", TypeArguments.Length: 1 } &&
        string.Equals(type.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal);
}
