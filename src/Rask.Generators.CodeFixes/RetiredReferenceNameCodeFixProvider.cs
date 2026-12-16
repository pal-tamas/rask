using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK375 — <c>BelongsTo&lt;X&gt;</c> becomes <c>References&lt;X&gt;</c>, and <c>BelongsTo.Of&lt;X, TId&gt;(id)</c>
///     <c>References.Of&lt;X, TId&gt;(id)</c>.
/// </summary>
/// <remarks>
///     The analyzer reports the name's identifier; the fix writes the new name over it and keeps everything around it — type
///     arguments, <c>?</c>, a namespace qualifier. Fix all covers a document, a project or the whole solution, so an app
///     moves in one pass.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredReferenceNameCodeFixProvider))]
[Shared]
public sealed class RetiredReferenceNameCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK375";
    private const string NewName = "References";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return;
        }

        foreach (var diagnostic in context.Diagnostics)
        {
            var token = root.FindToken(diagnostic.Location.SourceSpan.Start);
            if (!token.IsKind(SyntaxKind.IdentifierToken) || token.Span != diagnostic.Location.SourceSpan)
            {
                continue;
            }

            context.RegisterCodeFix(
                CodeAction.Create("Write " + NewName, ct => RenameAsync(context.Document, token.Span, ct), Id + "_References"),
                diagnostic);
        }
    }

    private static async Task<Document> RenameAsync(Document document, TextSpan span, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var token = root.FindToken(span.Start);
        var renamed = SyntaxFactory.Identifier(token.LeadingTrivia, NewName, token.TrailingTrivia);
        return document.WithSyntaxRoot(root.ReplaceToken(token, renamed));
    }
}
