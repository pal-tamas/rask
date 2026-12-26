using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK368 — <c>Timestamp</c>, Rask's own instant before there was one instant type: <c>public Timestamp CreatedAt { get; }</c>,
///     <c>Timestamp.Now</c>, <c>Rask.Values.Timestamp.Create(at)</c>. It is <c>Moment</c> now, held as it is, with the
///     same members, stored and sent the same way, so the compiler's CS0246 only says the name is gone. This says what
///     it is now, as an error, and the quick-fix (and Fix all) writes <c>Moment</c> in its place.
/// </summary>
/// <remarks>
///     Reported only where the name binds to nothing and <c>Moment</c> is what <c>Rask.Values</c> gives the file: an app's
///     own <c>Timestamp</c>, or a member named so (<c>entry.Timestamp</c>), is left alone.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RetiredTimestampAnalyzer : DiagnosticAnalyzer
{
    private const string Retired = "Timestamp";
    private const string MomentFullName = "Rask.Values.Moment";

    internal static readonly DiagnosticDescriptor Rask368 = new(
        "RASK368",
        "Timestamp is Moment now",
        "'Timestamp' is 'Moment' now — Rask's one instant type, with the same members, stored as the same UTC instant",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "Rask held its own times (CreatedAt, UpdatedAt, DeletedAt, a job's RunAt) as a Timestamp, a Moment "
                     + "of its own. There is one instant type now: Moment, which is held as it is and still derived from "
                     + "with rules of an app's own. Its column and its wire are unchanged, so a model that held a Timestamp "
                     + "migrates to nothing. The quick-fix writes Moment in place of Timestamp; Fix all does a whole "
                     + "document, project or solution.",
        helpLinkUri: DiagnosticHelp.Link("RASK368"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask368);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName(MomentFullName) is not { IsAbstract: false } moment)
            {
                return;
            }

            start.RegisterSyntaxNodeAction(ctx => Analyze(ctx, moment), SyntaxKind.IdentifierName);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol moment)
    {
        var name = (IdentifierNameSyntax)context.Node;
        if (!string.Equals(name.Identifier.ValueText, Retired, StringComparison.Ordinal) || name.Parent is NameColonSyntax or NameEqualsSyntax)
        {
            return;
        }

        var model = context.SemanticModel;
        var info = model.GetSymbolInfo(name, context.CancellationToken);
        if (info.Symbol is not null || !info.CandidateSymbols.IsEmpty)
        {
            return;
        }

        var reachesMoment = name.Parent switch
        {
            // `Rask.Values.Timestamp` — qualified by the namespace itself.
            QualifiedNameSyntax qualified when qualified.Right == name => IsRaskValues(model.GetSymbolInfo(qualified.Left, context.CancellationToken).Symbol),
            MemberAccessExpressionSyntax access when access.Name == name => IsRaskValues(model.GetSymbolInfo(access.Expression, context.CancellationToken).Symbol),
            AliasQualifiedNameSyntax => false,
            // A bare `Timestamp`: where the file reaches Rask.Values (a using, a global one), Moment is in reach by its name.
            _ => model.LookupNamespacesAndTypes(name.SpanStart, name: moment.Name).Any(s => SymbolEqualityComparer.Default.Equals(s, moment)),
        };

        if (reachesMoment)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rask368, name.GetLocation()));
        }
    }

    private static bool IsRaskValues(ISymbol? symbol) =>
        symbol is INamespaceSymbol ns && string.Equals(ns.ToDisplayString(), "Rask.Values", StringComparison.Ordinal);
}
