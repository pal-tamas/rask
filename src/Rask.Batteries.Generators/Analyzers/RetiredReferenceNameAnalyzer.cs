using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK374 — <c>BelongsTo&lt;X&gt;</c> is <c>References&lt;X&gt;</c> now, and <c>BelongsTo.Of&lt;X, TId&gt;(id)</c> is
///     <c>References.Of&lt;X, TId&gt;(id)</c>: the same reference to another aggregate, under the name that says it.
/// </summary>
/// <remarks>
///     The old type is gone from Rask.Data, so the name binds to nothing (CS0246 beside this) and is matched by name; an
///     app's own <c>BelongsTo</c> type still binds and is left alone. The quick-fix writes <c>References</c> in its place,
///     and Fix all does every one in the solution in one pass.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredReferenceNameAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK374";

    private const string Retired = "BelongsTo";

    internal static readonly DiagnosticDescriptor Rask374 = new(
        Id,
        "BelongsTo is References now",
        "'{0}' is '{1}' now",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "BelongsTo<X> was renamed References<X>, and BelongsTo.Of<X, TId>(id) References.Of<X, TId>(id): the same "
                     + "reference to another aggregate, mapped as before — no migration. ReferencesMany<X> is its set form.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask374);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            // Only where Rask.Data is referenced: an app of its own may well name a BelongsTo of its own.
            if (start.Compilation.GetTypeByMetadataName("Rask.Data.Aggregate`1") is null)
            {
                return;
            }

            start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.GenericName, SyntaxKind.IdentifierName);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var name = (SimpleNameSyntax)context.Node;
        if (!string.Equals(name.Identifier.ValueText, Retired, StringComparison.Ordinal) || Binds(context, name))
        {
            return;
        }

        var arguments = (name as GenericNameSyntax)?.TypeArgumentList.ToString() ?? string.Empty;
        var written = Retired + arguments;
        var replacement = "References" + arguments;
        context.ReportDiagnostic(Diagnostic.Create(Rask374, name.Identifier.GetLocation(), written, replacement));
    }

    // An app's own BelongsTo — a type, a method, a local — binds; the retired one binds to nothing.
    private static bool Binds(SyntaxNodeAnalysisContext context, SimpleNameSyntax name)
    {
        var info = context.SemanticModel.GetSymbolInfo(name, context.CancellationToken);
        var bound = info.Symbol ?? (info.CandidateSymbols.IsEmpty ? null : info.CandidateSymbols[0]);
        return bound is not null and not IErrorTypeSymbol;
    }
}
