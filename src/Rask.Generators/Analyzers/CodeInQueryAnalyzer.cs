using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Generators.Analyzers;

/// <summary>
///     RASK316 — a query reads a member of a code (<c>OrderBy(x =&gt; x.PackageType.Name)</c>), which lives in the code, not
///     in the database.
/// </summary>
/// <remarks>
///     A column holds a code's stored value and nothing else: its <c>Name</c>, its <c>Code</c>, whether it is retired and
///     any data the record carries are the code's, in memory. A query compares and orders by the code itself
///     (<c>x.PackageType == PackageType.Box</c>, <c>OrderBy(x =&gt; x.PackageType)</c>, <c>codes.Contains(x.PackageType)</c>), which is
///     its column. "In a query" is inside a lambda that becomes an expression tree — every LINQ provider's, Rask's reads
///     and EF Core's alike; a lambda over rows already read is a delegate and reads the name in memory.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CodeInQueryAnalyzer : DiagnosticAnalyzer
{
    private const string ExpressionNamespace = "System.Linq.Expressions";

    /// <summary>RASK316: A query reads a member of a code.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial record Colour : Code
    /// {
    ///     public static readonly Colour Red = new(1, "R");
    ///
    ///     public static readonly Colour Green = new(2, "G");
    /// }
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public Colour Colour { get; private set; }
    /// }
    ///
    /// public static class Listing
    /// {
    ///     public static IQueryable<Product> ByColour(IQueryable<Product> products) =>
    ///         products.OrderBy(p => p.Colour.Name);   // RASK316
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial record Colour : Code
    /// {
    ///     public static readonly Colour Red = new(1, "R");
    ///
    ///     public static readonly Colour Green = new(2, "G");
    /// }
    ///
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public Colour Colour { get; private set; }
    /// }
    ///
    /// public static class Listing
    /// {
    ///     public static IQueryable<Product> ByColour(IQueryable<Product> products) =>
    ///         products.OrderBy(p => p.Colour);
    /// }
    ///     ]]></code>
    /// </example>
    internal static readonly DiagnosticDescriptor Rask316 = new(
        "RASK316",
        "A query reads a member of a code",
        "'{0}' reads {1}.{2} inside a query — names live in code, not in the database: compare or order by '{3}' itself, or read the rows first and use {2} in memory",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        true,
        description: "A code (a record deriving from Rask.Values.Code or Code<TValue>) is stored as its value alone. Its Name, its "
                     + "Code, whether it is retired and any data it carries live in the code, so no database can compare, order or "
                     + "select by them. Compare and order by the code itself — x.PackageType == PackageType.Box, OrderBy(x => x.PackageType), "
                     + "codes.Contains(x.PackageType) — or read the rows and use the member in memory.",
        helpLinkUri: DiagnosticHelp.Link("RASK316"));

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask316);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Rask.Values.ICode") is null)
            {
                return;
            }

            start.RegisterSyntaxNodeAction(Analyze, SyntaxKind.SimpleMemberAccessExpression);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        var model = context.SemanticModel;
        if (model.GetSymbolInfo(access, context.CancellationToken).Symbol is not { IsStatic: false } member ||
            member.Kind is not (SymbolKind.Property or SymbolKind.Field or SymbolKind.Method) ||
            string.Equals(member.Name, nameof(Equals), StringComparison.Ordinal) ||
            model.GetTypeInfo(access.Expression, context.CancellationToken).Type is not { } held ||
            !AggregateShape.IsCode(held) ||
            !InExpressionTree(access, model, context))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rask316, access.Name.GetLocation(), access.ToString(), held.Name, member.Name, access.Expression.ToString()));
    }

    // Inside a lambda C# makes an expression tree of — a query's — at any depth: a lambda nested in one is part of it. One
    // handed to a method of the Rask namespace (the kit's columns, a bound field) names a member, and is no query.
    private static bool InExpressionTree(SyntaxNode node, SemanticModel model, SyntaxNodeAnalysisContext context)
    {
        for (var current = node.Parent; current is not null; current = current.Parent)
        {
            if (current is LambdaExpressionSyntax or AnonymousMethodExpressionSyntax &&
                model.GetTypeInfo(current, context.CancellationToken).ConvertedType is INamedTypeSymbol
                {
                    Name: "Expression", Arity: 1,
                } tree &&
                string.Equals(tree.ContainingNamespace?.ToDisplayString(), ExpressionNamespace, StringComparison.Ordinal))
            {
                return !HandedToTheKit(current, model, context);
            }

            if (current is MemberDeclarationSyntax)
            {
                return false;
            }
        }

        return false;
    }

    // A lambda handed to a method of Rask's own markup namespace — the kit's columns and bound controls.
    private static bool HandedToTheKit(SyntaxNode lambda, SemanticModel model, SyntaxNodeAnalysisContext context) =>
        lambda.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax call } } &&
        model.GetSymbolInfo(call, context.CancellationToken).Symbol is IMethodSymbol { ContainingNamespace: { } called } &&
        string.Equals(called.ToDisplayString(), "Rask", StringComparison.Ordinal);
}
