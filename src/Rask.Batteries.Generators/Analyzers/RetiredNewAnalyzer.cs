using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK379 — <c>X.New(…)</c> on an aggregate, an entry Rask no longer generates. It mapped a draft and saved nothing, past
///     the opener's own <c>before:</c>, so one built with it and one made with <c>X.Create(…)</c> could differ. The name binds
///     to nothing (CS0117) without saying what replaced it; this says so.
/// </summary>
/// <remarks>The quick-fix writes <c>X.Create(…)</c> where the save follows at once.</remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredNewAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK379";

    private static readonly DiagnosticDescriptor Rask379 = new(
        Id,
        "X.New(…) is gone: X.Create(…) makes one, X.Create(rows) many",
        "'{0}.New(…)' is gone — '{0}.Create(…)' makes one and saves it, and '{0}.Create(rows)' makes one of each row and saves "
        + "them all in one save; what was done between New and Save goes into the opener's 'before:', and FindOrCreate and "
        + "CreateOrUpdate take 'create: () => {0}.Create(…)'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "X.New(…) mapped a draft onto a new aggregate and saved nothing, without running the opener: what its "
                     + "'before:' sets was left out. Every aggregate is made by its opener now, X.Create(…), one at a time or — "
                     + "handed a list — many in one save and one transaction, so the two never differ.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask379);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.SimpleMemberAccessExpression);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        // Only where the name binds to nothing: a New the aggregate declares itself is the app's own.
        var access = (MemberAccessExpressionSyntax)context.Node;
        if (!string.Equals(access.Name.Identifier.ValueText, "New", StringComparison.Ordinal) ||
            context.SemanticModel.GetSymbolInfo(access, context.CancellationToken) is not { Symbol: null, CandidateSymbols.IsEmpty: true } ||
            context.SemanticModel.GetSymbolInfo(access.Expression, context.CancellationToken).Symbol is not INamedTypeSymbol type ||
            !AggregateShape.IsAggregate(type))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask379, access.GetLocation(), type.Name));
    }
}
