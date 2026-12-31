using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Analyzers;

// RASK395 — with <RaskEntries>Used</RaskEntries> a component is given the entries its own code names, read from the code
// as written. Code another generator adds to the component is not read, so `Card.Note("x")` in it finds the type, not the
// entry, and the compiler says only that the type has no such member. This says why, in generated code and in written
// code alike, and what to write.
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EntryNotGivenAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK395: A name is the component's type here, not its chain entry, because the entry was not given.</summary>
    /// <example>
    ///     <code lang="text"><![CDATA[
    /// <RaskEntries>Used</RaskEntries>
    ///
    /// // Page.Generated.g.cs, written by another generator:
    /// public partial class Page { private Component Row() => Card.Title("x"); }   // RASK395
    ///     ]]></code>
    ///     <code lang="text"><![CDATA[
    /// <RaskEntries>Used</RaskEntries>
    ///
    /// // Page.cs, the component's own code, names it:
    /// public partial class Page { private static readonly string[] Uses = [nameof(Card)]; }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask395 = new(
        "RASK395",
        "A component's chain entry was not given to this class",
        "'{0}' is the component's type here, not its chain entry. With <RaskEntries>Used</RaskEntries> a class is given the entries its own code names, "
        + "and another generator wrote the code that names '{0}'. Write the name in the class's own code too, such as nameof({0}), or set <RaskEntries>All</RaskEntries>.",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "RaskEntries=Used reads the names a component's own code writes, as written. Code another source generator "
                     + "adds to the component is not read, so a chain such as Card.Title(\"x\") in it binds to the type Card, "
                     + "which has no such member. Name the component anywhere in the class's own code (nameof(Card) is enough), "
                     + "or leave RaskEntries off so every class has every entry.",
        helpLinkUri: DiagnosticHelp.Link("RASK395"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask395);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterCompilationStartAction(static start =>
        {
            if (!start.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue("build_property.RaskEntries", out var mode)
                || !string.Equals(mode.Trim(), "Used", StringComparison.Ordinal))
            {
                return;
            }

            start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.SimpleMemberAccessExpression);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        if (access.Expression is not IdentifierNameSyntax name)
        {
            return;
        }

        var model = context.SemanticModel;
        if (model.GetSymbolInfo(name, context.CancellationToken).Symbol is not INamedTypeSymbol { IsAbstract: false } type
            || !ComponentSymbols.InheritsFromComponent(type)
            || model.GetSymbolInfo(access, context.CancellationToken) is not { Symbol: null, CandidateSymbols.IsEmpty: true })
        {
            return;
        }

        // Only inside a class that is given entries at all: a type with no builder surface says nothing about them.
        if (model.GetEnclosingSymbol(access.SpanStart, context.CancellationToken)?.ContainingType is not { } host
            || !DerivesFromMarkup(host))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rask395, name.GetLocation(), type.Name));
    }

    private static bool DerivesFromMarkup(INamedTypeSymbol type)
    {
        for (var t = type; t is not null; t = t.BaseType)
        {
            if (string.Equals(t.ToDisplayString(), "Rask.Core.RaskMarkup", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
