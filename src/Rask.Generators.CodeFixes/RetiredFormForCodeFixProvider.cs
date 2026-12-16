using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     Quick-fix for RASK337: <c>Form.For(Driver.Change, id).Saved("…")[f =&gt; [Ui.Field.Bind(() =&gt; f.Name)]]</c> becomes a
///     plain form — <c>Ui.Form.OnSubmit(async () =&gt; { await Driver.Change(id, Name!); Toast.Success("…"); })[Ui.Field.Bind(() =&gt; Name)]</c>
///     — the entry's parameters added as the component's own members, and for an edit an <c>OnMount</c> that reads them off
///     the stored aggregate. Fix all rewrites every one in the document, project or solution.
/// </summary>
/// <remarks>
///     The members are read off the generated entry the form called (<c>Driver.Change(id, name, …)</c>), so a create and an
///     update side by side share them. What a plain form drops on purpose — <c>.Missing</c>, <c>.Starting</c>, the bind
///     timing steps — is dropped; a row list starts empty and an edit's rows are not read back (the app maps its children).
/// </remarks>
[ExportCodeFixProvider(Microsoft.CodeAnalysis.LanguageNames.CSharp, Name = nameof(RetiredFormForCodeFixProvider))]
[Shared]
public sealed class RetiredFormForCodeFixProvider : CodeFixProvider
{
    private const string Title = "Write it as a plain form";
    private const string EquivalenceKey = "RASK337_PlainForm";
    private const int MostRewrites = 500;

    private static readonly SyntaxAnnotation Unfixable = new("RaskRetiredFormFor.Unfixable");

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK337"];

    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(static async (context, document, _) =>
            await FixEveryAsync(document, context.CancellationToken).ConfigureAwait(false));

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
            if (root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<InvocationExpressionSyntax>() is { } call
                && FormForRewrite.Plan(call, model, context.CancellationToken) is not null)
            {
                context.RegisterCodeFix(
                    CodeAction.Create(Title, ct => FixOneAsync(context.Document, call.Span, ct), EquivalenceKey),
                    diagnostic);
            }
        }
    }

    private static async Task<Document> FixOneAsync(Document document, Microsoft.CodeAnalysis.Text.TextSpan span, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (root?.FindNode(span, getInnermostNodeForTie: true).FirstAncestorOrSelf<InvocationExpressionSyntax>() is not { } call
            || model is null
            || FormForRewrite.Plan(call, model, cancellationToken) is not { } plan)
        {
            return document;
        }

        return await FormatAsync(document.WithSyntaxRoot(plan.Apply(root)), cancellationToken).ConfigureAwait(false);
    }

    // One at a time, each on a fresh semantic model: a rewrite adds members to the class the next one reads.
    private static async Task<Document> FixEveryAsync(Document document, CancellationToken cancellationToken)
    {
        for (var rewrites = 0; rewrites < MostRewrites; rewrites++)
        {
            var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
            var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
            if (root is null || model is null)
            {
                return document;
            }

            var call = root.DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .FirstOrDefault(c => !c.HasAnnotation(Unfixable) && FormForRewrite.IsFormFor(c, model, cancellationToken));
            if (call is null)
            {
                break;
            }

            document = FormForRewrite.Plan(call, model, cancellationToken) is { } plan
                ? document.WithSyntaxRoot(plan.Apply(root))
                : document.WithSyntaxRoot(root.ReplaceNode(call, call.WithAdditionalAnnotations(Unfixable)));
        }

        return await FormatAsync(document, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Document> FormatAsync(Document document, CancellationToken cancellationToken) =>
        await Formatter.FormatAsync(document, Formatter.Annotation, cancellationToken: cancellationToken).ConfigureAwait(false);
}
