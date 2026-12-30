using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Shared;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     RASK383 where a request that is not generated is written — <c>new Shop.CreateRequest { … }</c>,
///     <c>Shop.UpdateRequest.Of(id)</c>, <c>Shop.Create(new() { … })</c> — because the entry takes a value no request holds: the
///     compiler says only that the type or an argument is missing, this names the parameter.
/// </summary>
/// <remarks><c>b.Operation&lt;Shop.CreateRequest&gt;(…)</c> is <see cref="UnreadConfigurationAnalyzer" />'s, in the same words, as RASK172.</remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UngeneratedRequestAnalyzer : DiagnosticAnalyzer
{
    private const string Request = "Request";

    /// <summary>RASK383: The request of an entry is not generated, as the entry takes a value no request holds.</summary>
    /// <example>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public static Task<Product> Create(string name, Stream logo) => Create<Product>(() => new Product { Name = name });
    /// }
    ///
    /// public static class Seed
    /// {
    ///     public static Task Tea() => Product.Create(new() { Name = "Tea" });   // RASK383
    /// }
    ///     ]]></code>
    ///     <code><![CDATA[
    /// public sealed partial class Product : Aggregate<ProductId>
    /// {
    ///     public string Name { get; private set; } = "";
    ///
    ///     public static Task<Product> Create(string name, Stream logo) => Create<Product>(() => new Product { Name = name });
    /// }
    ///
    /// public static class Seed
    /// {
    ///     public static Task Tea(Stream logo) => Product.Create("Tea", logo);
    /// }
    ///     ]]></code>
    /// </example>
    private static readonly DiagnosticDescriptor Rask383 = new(
        "RASK383",
        "The request of an entry is not generated, as the entry takes a value no request holds",
        "{0} — call '{1}' with its parameters, or take a value object of what it means",
        DiagnosticHelp.Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Every entry of a partial aggregate gets a request, a member per parameter: a value (text, number, day, bool, "
                     + "enum, id, country, currency, code), a value object, a list of rows. An entry that takes anything else, a "
                     + "Stream, gets none, and none made of other members stands in for it. Nor does a step handed a list of ids "
                     + "named as a member they cannot be read off: its form would open empty, and a save clear the list.",
        helpLinkUri: DiagnosticHelp.Link("RASK383"));

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rask383);

    /// <summary>What is said of a request that is not generated: <c>'Tag.WeighRequest' is not generated, as its parameter …</c>.</summary>
    /// <param name="aggregate">The aggregate.</param>
    /// <param name="operation">The operation the request would be of.</param>
    /// <param name="why">Why it is not.</param>
    /// <returns>The words.</returns>
    internal static string NotGenerated(INamedTypeSymbol aggregate, string operation, string why) =>
        "'" + aggregate.Name + "." + operation + Request + "' is not generated, as " + why;

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(AnalyzeNamed, SyntaxKind.QualifiedName, SyntaxKind.SimpleMemberAccessExpression);
        context.RegisterSyntaxNodeAction(AnalyzeCall, SyntaxKind.InvocationExpression);
    }

    // `Shop.CreateRequest`, as a type or as what a static member is read off.
    private static void AnalyzeNamed(SyntaxNodeAnalysisContext context)
    {
        var (owner, name) = context.Node switch
        {
            QualifiedNameSyntax qualified => ((SyntaxNode)qualified.Left, qualified.Right),
            MemberAccessExpressionSyntax access => (access.Expression, access.Name),
            _ => throw new InvalidOperationException("Registered for no other syntax."),
        };
        var named = name.Identifier.ValueText;
        if (named.Length > Request.Length && named.EndsWith(Request, StringComparison.Ordinal) && !IsOperationLine(context.Node))
        {
            Report(context, owner, named.Substring(0, named.Length - Request.Length), context.Node, context.Node);
        }
    }

    // `Shop.Create(new() { … })`: a `new()` that names no request, handed to an entry that has none.
    private static void AnalyzeCall(SyntaxNodeAnalysisContext context)
    {
        if (context.Node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } call &&
            call.ArgumentList.Arguments.Select(static a => a.Expression).OfType<ImplicitObjectCreationExpressionSyntax>()
                .FirstOrDefault(static made => made.Initializer is not null) is { } made)
        {
            Report(context, access.Expression, access.Name.Identifier.ValueText, call, access, made);
        }
    }

    private static void Report(
        SyntaxNodeAnalysisContext context, SyntaxNode owner, string operation, SyntaxNode bound, SyntaxNode at, ExpressionSyntax? made = null)
    {
        var (model, token) = (context.SemanticModel, context.CancellationToken);
        if (model.GetSymbolInfo(owner, token).Symbol is INamedTypeSymbol { DeclaringSyntaxReferences.Length: > 0 } aggregate &&
            AggregateShape.IsAggregate(aggregate) &&
            (model.GetSymbolInfo(bound, token).Symbol is null || MakesOne(made, aggregate, model, token)) &&
            OperationGenerator.WhyNoRequest(operation, aggregate) is { } why)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rask383, at.GetLocation(), NotGenerated(aggregate, operation, why), aggregate.Name + "." + operation));
        }
    }

    // With no request to be, the `new()` is taken for the aggregate: the save of one in hand, `Shop.Create(shop)`, binds.
    private static bool MakesOne(ExpressionSyntax? made, INamedTypeSymbol aggregate, SemanticModel model, CancellationToken cancellationToken) =>
        made is not null && SymbolEqualityComparer.Default.Equals(model.GetTypeInfo(made, cancellationToken).Type, aggregate);

    private static bool IsOperationLine(SyntaxNode type) =>
        type.Parent is TypeArgumentListSyntax { Parent: GenericNameSyntax { Identifier.ValueText: "Operation" } };
}
