using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK223 — a dependent (an aggregate another holds in a <c>HasMany</c>) whose delete rule is not query-shaped: the
///     parent's delete then loads every dependent to ask it, where <c>yield return Problem.When(() =&gt; …, "…");</c>
///     would let it count the refusing ones in one query.
/// </summary>
/// <remarks>A suggestion: the rule is asked either way, and the parent's delete is still one cascading <c>DELETE</c>.</remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class QueryShapedDependentRuleAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic's id.</summary>
    public const string Id = "RASK223";

    private static readonly DiagnosticDescriptor Rule = new(
        Id,
        "A dependent's delete rule the parent's delete asks row by row",
        "'{0}' is a dependent of {1}.{2}, and its {3}() is asked of each {0} as {1}'s delete loads it — state each rule as "
        + "'yield return Problem.When(() => …, \"…\");' and the delete counts the refusing {0}s in one query",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "Deleting a parent asks the delete rule of every dependent it holds in a HasMany before its one cascading "
                     + "DELETE. A rule made of nothing but 'yield return Problem.When(() => condition, message);' statements — "
                     + "the condition over the dependent's own columns, the message reading none of them — is asked of all of "
                     + "them in one SELECT COUNT(*); any other rule loads each dependent to ask it. A suggestion.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Data.HasMany`1") is null)
            {
                return;
            }

            start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.MethodDeclaration);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var declaration = (MethodDeclarationSyntax)context.Node;
        if (!declaration.Modifiers.Any(SyntaxKind.OverrideKeyword) ||
            declaration.ParameterList.Parameters.Count != 0 ||
            !QueryShapedRulesShape.DeleteRuleNames.Contains(declaration.Identifier.ValueText, StringComparer.Ordinal) ||
            context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken)?.ContainingType is not { } dependent ||
            !AggregateShape.IsAggregate(dependent) ||
            HolderOf(dependent) is not { } holder ||
            QueryShapedRulesShape.IsQueryShaped(declaration, context.SemanticModel, context.CancellationToken))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rule, declaration.Identifier.GetLocation(), dependent.Name, holder.ContainingType.Name, holder.Name, declaration.Identifier.ValueText));
    }

    // The HasMany<Dependent> of an aggregate the dependent's BelongsTo names, or null when none holds it.
    private static IPropertySymbol? HolderOf(INamedTypeSymbol dependent) =>
        BelongsToShape.Of(dependent)
            .Where(static reference => !BelongsToShape.IsComputed(reference))
            .Select(static reference => BelongsToShape.TargetOf(reference.Type))
            .Where(static parent => parent is not null)
            .SelectMany(static parent => Members(parent!))
            .FirstOrDefault(property => DependentsShape.DependentOf(property.Type) is { } held && Holds(held, dependent));

    // The properties of the parent and of its bases.
    private static IEnumerable<IPropertySymbol> Members(INamedTypeSymbol parent)
    {
        for (var type = parent; type is not null; type = type.BaseType)
        {
            foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
            {
                yield return property;
            }
        }
    }

    // A HasMany of the dependent, or of a base its rows are.
    private static bool Holds(INamedTypeSymbol held, INamedTypeSymbol dependent)
    {
        for (var type = dependent; type is not null; type = type.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(type, held))
            {
                return true;
            }
        }

        return false;
    }
}
