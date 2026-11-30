using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK043 and RASK118 (a chain entry named outside a component): import the project's Markup class with
// `using static <Root>.Markup;` below the namespace line — or, where no import can reach the name (the component is
// declared in the file's own namespace, or nested in a type), start the chain from `Markup.X`.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(MarkupImportCodeFixProvider))]
[Shared]
public sealed class MarkupImportCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create("RASK043", "RASK118");

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        if (!diagnostic.Properties.TryGetValue(MarkupImport.ClassProperty, out var markup) || markup is null)
        {
            return;
        }

        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not { } node
            || Head(node) is not { } head)
        {
            return;
        }

        if (diagnostic.Properties.ContainsKey(MarkupImport.QualifyProperty))
        {
            context.RegisterCodeFix(
                CodeAction.Create(
                    $"Start the chain from Markup.{head.Identifier.ValueText}",
                    ct => QualifyAsync(context.Document, head, markup, ct),
                    "RASK118_QualifyMarkup"),
                diagnostic);
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                $"Add 'using static {markup};' below the namespace line",
                _ => Task.FromResult(context.Document.WithSyntaxRoot(MarkupImport.WithImport(root, node, markup))),
                "RASK118_ImportMarkup"),
            diagnostic);
    }

    // The bare name the chain starts from: the reported node itself (RASK043), or the head of the member access
    // (RASK118, reported on `OrderReceipt.OrderId`).
    private static SimpleNameSyntax? Head(SyntaxNode node) => node switch
    {
        MemberAccessExpressionSyntax { Expression: SimpleNameSyntax name } => name,
        SimpleNameSyntax name => name,
        _ => null,
    };

    private static async Task<Document> QualifyAsync(
        Document document, SimpleNameSyntax head, string markup, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (model is null || root is null)
        {
            return document;
        }

        var qualified = SyntaxFactory.ParseExpression(MarkupImport.Qualifier(model, head.SpanStart, markup) + "." + head)
            .WithTriviaFrom(head);
        return document.WithSyntaxRoot(root.ReplaceNode(head, qualified));
    }
}
