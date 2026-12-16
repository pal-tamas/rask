using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.Shared;

/// <summary>
///     The shape of <c>public ReferencesMany&lt;Card&gt; Cards { get; } = [];</c>: a set of another aggregate's ids an
///     aggregate holds, mapped as a table of its own.
/// </summary>
internal static class ReferencesManyShape
{
    /// <summary>The type's simple name.</summary>
    public const string Name = "ReferencesMany";

    /// <summary>The suffix of the file generated for an aggregate's sets.</summary>
    public const string GeneratedFileSuffix = ".ReferencesMany.g.cs";

    /// <summary><c>ReferencesMany&lt;X&gt;</c>, <c>Rask.Data.ReferencesMany&lt;X&gt;</c>: the syntax alone.</summary>
    public static bool Names(TypeSyntax type) => type switch
    {
        QualifiedNameSyntax qualified => Names(qualified.Right),
        AliasQualifiedNameSyntax alias => Names(alias.Name),
        GenericNameSyntax { Identifier.ValueText: Name, TypeArgumentList.Arguments.Count: 1 } => true,
        _ => false,
    };

    /// <summary>The target of a <c>ReferencesMany&lt;X&gt;</c>, or null for any other type.</summary>
    public static INamedTypeSymbol? TargetOf(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: Name, TypeArguments.Length: 1 } named &&
        string.Equals(named.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal) &&
        named.TypeArguments[0] is INamedTypeSymbol target
            ? target
            : null;

    /// <summary>Whether <paramref name="property" /> is a set of ids.</summary>
    public static bool Is(IPropertySymbol property) => !property.IsStatic && TargetOf(property.Type) is not null;

    /// <summary>The row type generated for the set <paramref name="property" />.</summary>
    public static string RowName(string property) => "__" + property + "Row";

    /// <summary>The hidden navigation generated for the set <paramref name="property" />.</summary>
    public static string NavigationName(string property) => "__" + property + "Rows";

    /// <summary>What keeps <paramref name="property" /> from being mapped as a set: each a sentence, none when it can be.</summary>
    public static List<string> ProblemsOf(IPropertySymbol property, PropertyDeclarationSyntax declaration)
    {
        var problems = new List<string>();
        var owner = property.ContainingType;
        var target = TargetOf(property.Type)!;

        if (property.IsStatic)
        {
            problems.Add("it is static, and a set of ids is an aggregate's");
        }
        else if (!ReferencesShape.IsGetOnlyAuto(declaration) || declaration.Initializer is null)
        {
            problems.Add($"a set is declared one way: 'public {ReferencesShape.Display(property)} {property.Name} {{ get; }} = [];'");
        }

        if (!AggregateShape.IsAggregate(owner))
        {
            problems.Add($"'{owner.Name}' is no aggregate, and only an aggregate holds a set of another aggregate's ids");
        }
        else if (owner.IsGenericType || owner.ContainingType is not null)
        {
            problems.Add($"'{owner.Name}' is {(owner.IsGenericType ? "generic" : "nested")}, so Rask cannot generate the set's row into it");
        }
        else if (!owner.DeclaringSyntaxReferences.Select(static r => r.GetSyntax()).OfType<TypeDeclarationSyntax>()
                     .Any(static t => t.Modifiers.Any(SyntaxKind.PartialKeyword)))
        {
            problems.Add($"'{owner.Name}' is not partial, and Rask generates the set's row into it: declare it 'partial'");
        }
        else if (!AggregateShape.TryGetIdType(owner, out var key) || key is INamedTypeSymbol { IsTupleType: true })
        {
            problems.Add($"'{owner.Name}' is keyed by several columns, and a set's row holds one owner id");
        }

        if (!AggregateShape.IsAggregate(target))
        {
            problems.Add($"'{target.Name}' is no aggregate: a set holds another aggregate's ids");
        }
        else if (target.AllInterfaces.Any(static i => string.Equals(i.Name, "ITenant", StringComparison.Ordinal) &&
                                                       string.Equals(i.ContainingNamespace?.ToDisplayString(), "Rask.Data", StringComparison.Ordinal)))
        {
            problems.Add($"'{target.Name}' is the tenant, which IBelongsTo<{target.Name}> keeps");
        }
        else if (!AggregateShape.TryGetIdType(target, out var targetKey) || targetKey is INamedTypeSymbol { IsTupleType: true })
        {
            problems.Add($"'{target.Name}' is keyed by several columns, and a set's row holds one id of it");
        }

        return problems;
    }
}
