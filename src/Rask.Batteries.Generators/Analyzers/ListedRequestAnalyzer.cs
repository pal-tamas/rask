using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK381 — an entry of the generated request called with the request's members as parameters:
///     <c>Product.Create(name, price)</c>, <c>Product.Update(id, version, name, price)</c>. Rask no longer generates that
///     overload: an optional parameter left out was null, and wrote null over what the member starts at or what is stored. The
///     call binds to nothing without saying what to write instead; this says so.
/// </summary>
/// <remarks>The quick-fix writes the request, the parameters left out still left out.</remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ListedRequestAnalyzer : DiagnosticAnalyzer
{
    internal const string Id = "RASK381";

    private static readonly DiagnosticDescriptor Rask381 = new(
        Id,
        "An entry takes its request, not the request's members as parameters",
        "'{0}.{1}' takes its request and no longer lists its members as parameters — write '{0}.{2}({3}new() {{ {4} }})'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The overloads that listed a generated CreateRequest's or UpdateRequest's members as parameters are gone. "
                     + "An optional parameter left out was null, and wrote null over what the member starts at, or over what is "
                     + "stored. On the request, a member nothing set is known to be unset.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    // The same id for the row type an app's draft takes, whose optional parameters had the same silent null.
    private static readonly DiagnosticDescriptor Rask381Row = new(
        Id,
        "An entry takes its request, not the request's members as parameters",
        "'{0}' takes no parameters any more — write 'new {0} {{ {1} }}'",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The row Rask generates for a child has its members to set, not parameters: one left out keeps where the "
                     + "child starts it, or what the child the row's Id names holds, where a left-out parameter wrote null.",
        helpLinkUri: DiagnosticHelp.Link(Id));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask381, Rask381Row);

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeRow, SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression);
    }

    private static void AnalyzeRow(SyntaxNodeAnalysisContext context)
    {
        var made = (BaseObjectCreationExpressionSyntax)context.Node;
        if (RequestCall.RowOf(made, context.SemanticModel, context.CancellationToken) is var (row, given))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask381Row, made.NewKeyword.GetLocation(), row.Name, string.Join(", ", given.Select(static g => g.Member.Name + " = …"))));
        }
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (RequestCall.Of(call, context.SemanticModel, context.CancellationToken) is not { } listed)
        {
            return;
        }

        var lead = string.Concat(listed.Lead.Select(static a => CodeText.SingleLine(a.ToString()) + ", "));
        var members = listed.Given.Count == 0 ? "…" : string.Join(", ", listed.Given.Select(static g => g.Member.Name + " = …"));
        context.ReportDiagnostic(Diagnostic.Create(
            Rask381, call.Expression.GetLocation(), listed.Aggregate.Name, ((MemberAccessExpressionSyntax)call.Expression).Name.Identifier.ValueText,
            listed.Entry, lead, members));
    }
}
