using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Shared;

namespace Rask.Generators;

/// <summary>
///     Completes the one line a typed id is — <c>public readonly partial record struct VehicleId(int Value);</c> — into
///     a value that parses, prints, travels as JSON and binds from a route.
/// </summary>
/// <remarks>
///     An entity that names a key nobody declared — <c>Vehicle : Aggregate&lt;VehicleId&gt;</c> and no <c>VehicleId</c> —
///     gets the declaration too, <c>VehicleId(Guid Value)</c> in the entity's namespace, so the app writes nothing; an
///     explicit one (an <c>int</c> id, or one with its own documentation) wins. See <see cref="ImpliedTypedId" />.
///     What counts as a typed id is <see cref="TypedIdShape" />'s rule, so the routes generator, which cannot see this
///     output, agrees with it. Its EF Core value converter is the model registry's (Rask.Data), which reads the same
///     positional <c>Value</c>.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed partial class TypedIdGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var ids = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => TypedIdShape.IsCandidate(node),
                static (ctx, ct) => ctx.SemanticModel.GetDeclaredSymbol((RecordDeclarationSyntax)ctx.Node, ct) is INamedTypeSymbol symbol
                    ? Describe(symbol)
                    : null)
            .Where(static id => id is not null)
            .Select(static (id, _) => id!)
            .Collect();

        // `Vehicle : Aggregate<VehicleId>` with no VehicleId anywhere: the id is written here, whole.
        var implied = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is ClassDeclarationSyntax { BaseList: not null } declaration && NamesAGenericBase(declaration),
                static (ctx, ct) => ctx.SemanticModel.GetDeclaredSymbol((ClassDeclarationSyntax)ctx.Node, ct) is INamedTypeSymbol symbol
                    ? DescribeImplied(symbol, ctx.SemanticModel.Compilation)
                    : null)
            .Where(static id => id is not null)
            .Select(static (id, _) => id!)
            .Collect();

        // The names the app's own `global using X = …;` lines already claim: an alias of ours beside one is CS1537.
        var aliased = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is UsingDirectiveSyntax { Alias: not null } directive && directive.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword),
                static (ctx, _) => ((UsingDirectiveSyntax)ctx.Node).Alias!.Name.Identifier.ValueText)
            .Collect();

        context.RegisterSourceOutput(ids, static (spc, all) =>
        {
            // A typed id split over two partial files is matched once per file; it is completed once.
            foreach (var id in all.GroupBy(static id => id.FullName, StringComparer.Ordinal).Select(static g => g.First()))
            {
                spc.AddSource(id.HintName, SourceText.From(Render(id), Encoding.UTF8));
            }
        });

        context.RegisterSourceOutput(implied.Combine(aliased), static (spc, pair) => EmitImplied(spc, pair.Left, pair.Right));

        // A referenced project's implied ids by their bare names here too — an app's tests name them as the app does.
        var referenced = context.CompilationProvider.Select(static (compilation, _) => ReferencedImplied(compilation));
        context.RegisterSourceOutput(referenced.Combine(implied).Combine(aliased),
            static (spc, all) => EmitReferenced(spc, all.Left.Left, all.Left.Right, all.Right));
    }

    // One id per namespace and name, however many partial declarations of however many entities name it; public when
    // any entity naming it is.
    private static void EmitImplied(SourceProductionContext spc, ImmutableArray<ImpliedId> all, ImmutableArray<string> aliasedByApp)
    {
        var ids = all
            .GroupBy(static id => id.FullName, StringComparer.Ordinal)
            .Select(static g => g.First() with { IsPublic = g.Any(static id => id.IsPublic) })
            .OrderBy(static id => id.FullName, StringComparer.Ordinal)
            .ToList();

        ExportImplied(spc, ids);

        foreach (var id in ids)
        {
            var typedId = new TypedId(id.Namespace, id.Name, id.FullName, TypedIdValue.Guid,
                false, false, false, false, false, false, id.IsPublic ? "public" : "internal");
            spc.AddSource(typedId.HintName, SourceText.From(Render(typedId), Encoding.UTF8));
        }

        // Each one by its bare name from everywhere in the project, as other generators — which see only the name the
        // author wrote — write it into their own namespaces. Not for a name another type of this project already has, nor
        // one two namespaces each get an id of, nor one the app already aliases itself (to this id, most often).
        var taken = new HashSet<string>(aliasedByApp, StringComparer.Ordinal);
        var aliases = ids
            .Where(id => id.Namespace is not null && !id.NameTaken && !taken.Contains(id.Name))
            .GroupBy(static id => id.Name, StringComparer.Ordinal)
            .Where(static g => g.Count() == 1)
            .Select(static g => g.First())
            .ToList();
        if (aliases.Count == 0)
        {
            return;
        }

        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        foreach (var id in aliases)
        {
            sb.Append("global using ").Append(id.Name).Append(" = ").Append(id.FullName).AppendLine(";");
        }

        spc.AddSource("Rask.ImpliedTypedIds.g.cs", SourceText.From(sb.ToString(), Encoding.UTF8));
    }

    // The syntax half: an implied id is written as a type argument of the class's own base — Aggregate<VehicleId>.
    private static bool NamesAGenericBase(ClassDeclarationSyntax declaration) =>
        declaration.BaseList!.Types.Any(static t => t.Type is GenericNameSyntax or QualifiedNameSyntax { Right: GenericNameSyntax });

    private static ImpliedId? DescribeImplied(INamedTypeSymbol entity, Compilation compilation)
    {
        if (ImpliedTypedId.Of(entity) is not { } id)
        {
            return null;
        }

        var ns = id.Namespace.Length == 0 ? null : id.Namespace;
        return new ImpliedId(
            ns,
            id.Name,
            ns is null ? "global::" + id.Name : "global::" + ns + "." + id.Name,
            IsVisible(entity),
            compilation.GetSymbolsWithName(id.Name, SymbolFilter.Type).Any());
    }

    // An id as visible as the entity whose key it is: a public aggregate with an internal key would not compile.
    private static bool IsVisible(INamedTypeSymbol entity)
    {
        for (var type = entity; type is not null; type = type.ContainingType)
        {
            if (type.DeclaredAccessibility != Accessibility.Public)
            {
                return false;
            }
        }

        return true;
    }

    private static TypedId? Describe(INamedTypeSymbol symbol)
    {
        var value = TypedIdShape.Of(symbol);
        if (value == TypedIdValue.None)
        {
            return null;
        }

        var ns = symbol.ContainingNamespace.IsGlobalNamespace ? null : symbol.ContainingNamespace.ToDisplayString();

        return new TypedId(
            ns,
            symbol.Name,
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            value,
            DeclaresCreate(symbol),
            Declares(symbol, "Parse"),
            Declares(symbol, "TryParse"),
            Declares(symbol, nameof(ToString)),
            Declares(symbol, "CompareTo") || Declares(symbol, "op_LessThan"),
            symbol.GetAttributes().Any(static a =>
                a.AttributeClass?.ToDisplayString() is "System.Text.Json.Serialization.JsonConverterAttribute"),
            null);
    }

    // What the author already wrote wins: the generated half only fills in what is missing.
    private static bool Declares(INamedTypeSymbol symbol, string name) =>
        symbol.GetMembers(name).Any(static member => !member.IsImplicitlyDeclared);

    // Only a parameterless static Create() stands in for the generated one: a hand-written Create(Guid) or Create(string)
    // is an overload beside it, not a clash.
    private static bool DeclaresCreate(INamedTypeSymbol symbol) =>
        symbol.GetMembers("Create").OfType<IMethodSymbol>()
            .Any(static method => !method.IsImplicitlyDeclared && method.IsStatic && method.Parameters.Length == 0);

    /// <summary>One typed id, as far as its generated half needs to know it.</summary>
    private sealed record TypedId(
        string? Namespace,
        string Name,
        string FullName,
        TypedIdValue Value,
        bool HasCreate,
        bool HasParse,
        bool HasTryParse,
        bool HasToString,
        bool HasCompareTo,
        bool HasJsonConverter,
        string? DeclaredAs)
    {
        public string HintName => FullName.Replace("global::", "") + ".TypedId.g.cs";
    }

    /// <summary>
    ///     An id an entity names as its key and nobody declared; <see cref="NameTaken" /> when another type of the project
    ///     has its simple name, so no alias may claim it.
    /// </summary>
    private sealed record ImpliedId(string? Namespace, string Name, string FullName, bool IsPublic, bool NameTaken);
}
