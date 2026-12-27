using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     <c>b.Operation(c =&gt; c.Update, forUpdate: true)</c> where <c>c.Update</c> is a group of two — the aggregate's own
///     <c>Update(…)</c> and the base's <c>Update(object)</c> — so no lambda can name it (CS8917, CS1662): this writes the
///     request form, <c>b.Operation&lt;GasRefundCase.UpdateRequest&gt;(forUpdate: true)</c>, which names the one entry.
/// </summary>
/// <remarks>
///     A child collection's lock (<c>forUpdate: c =&gt; c.Parts</c>) has no request form, so such a call is not offered it.
///     Fix all does a document, a project or the solution.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(OperationRequestFormCodeFixProvider))]
[Shared]
public sealed class OperationRequestFormCodeFixProvider : CodeFixProvider
{
    private const string Title = "Name the operation by its request";

    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["CS8917", "CS1662"];

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return;
        }

        foreach (var diagnostic in context.Diagnostics)
        {
            if (LambdaForm(root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)) is { } call &&
                AggregateOf(model, call, context.CancellationToken) is { } aggregate)
            {
                context.RegisterCodeFix(
                    CodeAction.Create(Title, ct => RewriteAsync(context.Document, call, aggregate, ct), nameof(OperationRequestFormCodeFixProvider)),
                    diagnostic);
            }
        }
    }

    // `b.Operation(c => c.Update, …)` around the node the compiler reported.
    private static InvocationExpressionSyntax? LambdaForm(SyntaxNode node) =>
        node.AncestorsAndSelf().OfType<InvocationExpressionSyntax>().FirstOrDefault(static call =>
            call is
            {
                Expression: MemberAccessExpressionSyntax { Name: IdentifierNameSyntax { Identifier.ValueText: "Operation" } },
                ArgumentList.Arguments: { Count: > 0 } arguments,
            } &&
            arguments[0] is { NameColon: null, Expression: SimpleLambdaExpressionSyntax { Body: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax } } } &&
            !arguments.Skip(1).Any(static a => a.Expression is LambdaExpressionSyntax));

    // The aggregate whose builder the call is made on: `EntityTypeBuilder<GasRefundCase>`.
    private static INamedTypeSymbol? AggregateOf(SemanticModel model, InvocationExpressionSyntax call, CancellationToken cancellationToken) =>
        call.Expression is MemberAccessExpressionSyntax access &&
        model.GetTypeInfo(access.Expression, cancellationToken).Type is INamedTypeSymbol { Name: "EntityTypeBuilder", TypeArguments.Length: 1 } builder &&
        builder.TypeArguments[0] is INamedTypeSymbol aggregate
            ? aggregate
            : null;

    private static async Task<Document> RewriteAsync(
        Document document, InvocationExpressionSyntax call, INamedTypeSymbol aggregate, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null || call.Expression is not MemberAccessExpressionSyntax access ||
            call.ArgumentList.Arguments[0].Expression is not SimpleLambdaExpressionSyntax { Body: MemberAccessExpressionSyntax member })
        {
            return document;
        }

        var request = SyntaxFactory.ParseTypeName(aggregate.Name + "." + member.Name.Identifier.ValueText + "Request");
        var named = SyntaxFactory.GenericName(access.Name.Identifier, SyntaxFactory.TypeArgumentList(SyntaxFactory.SingletonSeparatedList(request)))
            .WithTriviaFrom(access.Name);
        var arguments = call.ArgumentList.WithArguments(call.ArgumentList.Arguments.RemoveAt(0));
        var rewritten = call.WithExpression(access.WithName(named)).WithArgumentList(arguments);
        return document.WithSyntaxRoot(root.ReplaceNode(call, rewritten));
    }
}
