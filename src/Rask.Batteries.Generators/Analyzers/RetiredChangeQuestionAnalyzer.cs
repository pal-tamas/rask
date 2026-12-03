using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK224 — an aggregate still asks <c>IsNew</c> or <c>IsChanged(…)</c>, which the hooks replaced: a rule only a new
///     aggregate is asked goes in <c>Creating()</c>, one only a stored one is asked in <c>Updating(changed)</c>, told what
///     changes (<c>changed.Has(() =&gt; X)</c>, <c>changed.AnyExcept(() =&gt; X)</c>).
/// </summary>
/// <remarks>
///     Reported where the name binds to nothing — the base no longer has it — so an aggregate's own member of that name
///     is left alone. RASK203's quick-fix splits a <c>Rules()</c> where the move is mechanical; what it cannot split is
///     this diagnostic's to point at.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredChangeQuestionAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK224";

    private static readonly DiagnosticDescriptor Rask215 = new(
        Id,
        "IsNew and IsChanged(…) are retired: the save's hooks say it",
        "'{0}' is retired — move this rule into 'Creating()' (only a new {1}) or 'Updating(Changes changed)' (only a stored one: changed.Has(() => X), changed.Was(() => X), changed.AnyExcept(() => X))",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An aggregate's rules no longer ask what the save writes: Saving() runs on every save, Creating() only "
                     + "when the save inserts the aggregate, Updating(changed) only when it changes a stored one, given what "
                     + "changes. A rule that asked IsNew or IsChanged(…) moves into the hook whose path it was about.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask215);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.IdentifierName);
    }

    /// <summary>Whether <paramref name="name" /> is one of the retired questions, by its text.</summary>
    internal static bool IsRetiredName(string name) =>
        string.Equals(name, "IsNew", StringComparison.Ordinal) || string.Equals(name, "IsChanged", StringComparison.Ordinal);

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var name = (IdentifierNameSyntax)context.Node;
        if (!IsRetiredName(name.Identifier.ValueText) ||
            (name.Parent is MemberAccessExpressionSyntax access && access.Name == name && access.Expression is not ThisExpressionSyntax) ||
            context.ContainingSymbol?.ContainingType is not { } type ||
            !AggregateShape.IsAggregate(type))
        {
            return;
        }

        var info = context.SemanticModel.GetSymbolInfo(name, context.CancellationToken);
        if (info.Symbol is not null || !info.CandidateSymbols.IsEmpty)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask215, name.GetLocation(), name.Identifier.ValueText, type.Name));
    }
}
