using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK389 — a page's query hands its page number to a method of another class, <c>Query(() =&gt; reports.Page(Page, Depot))</c>. Rask
///     takes a list back to its first page when a filter changes by the member <c>Paginate</c> or <c>Skip</c> is handed, and here it sees neither.
/// </summary>
/// <remarks>
///     The number is known by how it is declared: a whole number that starts at 1. A suggestion: the method may read it as something else.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HandedPageAnalyzer : DiagnosticAnalyzer
{
    /// <summary>RASK389: A filter leaves this list on the page it was on.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed class Rows
    /// {
    ///     public Task<string[]> Read(string? depot, int page) => Task.FromResult<string[]>([depot + " " + page]);
    /// }
    ///
    /// [Route("/rows")]
    /// public sealed partial class RowsPage(Rows rows) : Component
    /// {
    ///     [QueryParam] public string? Depot { get; set; }
    ///
    ///     [QueryParam] public int Page { get; set; } = 1;
    ///
    ///     private Query<string[]> Shown => Query(() => rows.Read(Depot, Page));   // RASK389
    ///
    ///     protected override Component? Render() =>
    ///         Div[Button.OnClick(() => Depot = "north")["North"], P[string.Join(", ", Shown.Data ?? [])]];
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed class Rows
    /// {
    ///     public Task<string[]> Read(string? depot) => Task.FromResult<string[]>([depot + " 1", depot + " 2"]);
    /// }
    ///
    /// [Route("/rows")]
    /// public sealed partial class RowsPage(Rows rows) : Component
    /// {
    ///     [QueryParam] public string? Depot { get; set; }
    ///
    ///     [QueryParam] public int Page { get; set; } = 1;
    ///
    ///     private Query<string[]> Shown => Query(async () => (await rows.Read(Depot)).Skip((Page - 1) * 20).Take(20).ToArray());
    ///
    ///     protected override Component? Render() =>
    ///         Div[Button.OnClick(() => Depot = "north")["North"], P[string.Join(", ", Shown.Data ?? [])]];
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rule = new(
        "RASK389",
        "A filter leaves this list on the page it was on",
        "'{0}' hands '{1}' on, so Rask cannot tell it is the page of these rows: where the code changes '{2}', write '{1} = 1' beside it",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "A page member that Paginate or Skip is handed goes back to its first page by itself when another [QueryParam] of the "
                     + "same query changes. One handed to a method of another class cannot be told from any other number: page the rows in "
                     + "the query, or set the page to 1 where a filter is set.",
        helpLinkUri: DiagnosticHelp.Link("RASK389"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterOperationAction(Analyze, OperationKind.Invocation);
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var query = (IInvocationOperation)context.Operation;
        if (!QueryCalls.IsQuery(query.TargetMethod) || QueryCalls.LambdaOf(query) is not { } read)
        {
            return;
        }

        var calls = read.Body.DescendantsAndSelf().OfType<IInvocationOperation>().ToList();
        if (calls.Any(static call => call.TargetMethod.Name is "Paginate" or "Skip"))
        {
            return;
        }

        var addressed = new HashSet<IPropertySymbol>(
            read.Body.DescendantsAndSelf().OfType<IPropertyReferenceOperation>().Select(static r => r.Property).Where(IsQueryParam), SymbolEqualityComparer.Default);
        foreach (var call in calls.Where(call => !IsKnown(call.TargetMethod, context.ContainingSymbol.ContainingType)))
        {
            foreach (var handed in call.Arguments.Select(static a => QueryCalls.Unwrap(a.Value)).OfType<IPropertyReferenceOperation>())
            {
                if (addressed.Contains(handed.Property) && SaysAPage(handed.Property, context)
                    && addressed.Where(other => !SymbolEqualityComparer.Default.Equals(other, handed.Property)).Select(static other => other.Name)
                        .OrderBy(static name => name, System.StringComparer.Ordinal).FirstOrDefault() is { } filter)
                {
                    context.ReportDiagnostic(Diagnostic.Create(Rule, handed.Syntax.GetLocation(), call.TargetMethod.Name, handed.Property.Name, filter));
                }
            }
        }
    }

    // The page's own methods are read through (QuerySiteGenerator), and Rask's page rows by Paginate alone.
    private static bool IsKnown(IMethodSymbol method, INamedTypeSymbol component) =>
        SymbolEqualityComparer.Default.Equals(method.ContainingType, component)
        || method.ContainingNamespace?.ToDisplayString() is { } ns && (string.Equals(ns, "Rask", System.StringComparison.Ordinal) || ns.StartsWith("Rask.", System.StringComparison.Ordinal) || ns.StartsWith("System", System.StringComparison.Ordinal));

    private static bool IsQueryParam(IPropertySymbol property) =>
        property.GetAttributes().Any(static a => a.AttributeClass is { Name: "QueryParamAttribute" } attribute
                                                 && string.Equals(attribute.ContainingNamespace.ToDisplayString(), "Rask.Core.Routing", System.StringComparison.Ordinal));

    private static bool SaysAPage(IPropertySymbol property, OperationAnalysisContext context) =>
        property.Type.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64
        && property.DeclaringSyntaxReferences.Any(declared =>
            declared.GetSyntax(context.CancellationToken) is PropertyDeclarationSyntax { Initializer.Value: LiteralExpressionSyntax { Token.Value: 1 or 1L } });
}
