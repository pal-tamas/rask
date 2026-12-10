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

/// <summary>
///     The quick-fixes that write a read in the read face's own words, each the text its analyzer worked out:
///     RASK299 <c>await Driver.Where(d =&gt; d.Id == id).First()</c> → <c>await Driver.Single(id)</c>; RASK300
///     <c>t.ProviderId == id</c> → <c>t.Provider == id</c>; RASK301 <c>d.Name.Value.Contains(typed)</c> →
///     <c>d.Name.Contains(typed)</c> and <c>OrderBy(d =&gt; d.Name.Value)</c> → <c>OrderBy(d =&gt; d.Name)</c>; RASK308
///     <c>t.Provider == default</c> → <c>t.Provider == null</c>.
/// </summary>
/// <remarks>
///     The analyzer reports the expression to replace and hands its replacement as the <c>Replacement</c> property, so the
///     fix and the message say the same; Fix all makes every one.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(QueryShorthandCodeFixProvider))]
[Shared]
public sealed class QueryShorthandCodeFixProvider : CodeFixProvider
{
    private const string Replacement = "Replacement";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK299", "RASK300", "RASK301", "RASK308"];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        foreach (var diagnostic in context.Diagnostics)
        {
            if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not ExpressionSyntax written ||
                written.Span != diagnostic.Location.SourceSpan ||
                !diagnostic.Properties.TryGetValue(Replacement, out var replacement) || replacement is null)
            {
                continue;
            }

            context.RegisterCodeFix(
                CodeAction.Create(
                    "Write " + replacement,
                    ct => ApplyAsync(context.Document, written, replacement, ct),
                    diagnostic.Id + "_Shorthand"),
                diagnostic);
        }
    }

    private static async Task<Document> ApplyAsync(Document document, ExpressionSyntax written, string replacement, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        return root is null
            ? document
            : document.WithSyntaxRoot(root.ReplaceNode(written, SyntaxFactory.ParseExpression(replacement).WithTriviaFrom(written)));
    }
}
