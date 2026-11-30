using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK200 — takes the obsolete <c>InTextOrder()</c> out: <c>OrderBy(d =&gt; d.Name.InTextOrder())</c> becomes
///     <c>OrderBy(d =&gt; d.Name)</c>, and <c>TextOrderExtensions.InTextOrder(d.Name)</c> its argument. A bare
///     <c>OrderBy</c> is in the app's language's order on every database.
/// </summary>
/// <remarks>
///     RASK200 is the compiler's own warning for the <c>[Obsolete]</c> on the method, so it fires in every build with
///     no analyzer to load. Fix all takes every call of a document, a project or a solution out in one pass.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(InTextOrderCodeFixProvider))]
[Shared]
public sealed class InTextOrderCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK200";
    private const string Title = "Take InTextOrder() out: a bare OrderBy is in the app's language";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(static async (context, document, diagnostics) =>
            await RemoveAsync(document, diagnostics, context.CancellationToken).ConfigureAwait(false));

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            context.RegisterCodeFix(
                CodeAction.Create(Title, ct => RemoveAsync(context.Document, [diagnostic], ct), Id),
                diagnostic);
        }

        return Task.CompletedTask;
    }

    private static async Task<Document> RemoveAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var calls = diagnostics
            .Select(d => root.FindNode(d.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<InvocationExpressionSyntax>())
            .Where(static c => c is not null && Text(c) is not null)
            .Cast<InvocationExpressionSyntax>()
            .Distinct()
            .ToList();

        // Innermost first is what ReplaceNodes hands over: a call inside another's argument is already taken out.
        var edited = root.ReplaceNodes(calls, static (_, rewritten) => Text(rewritten)?.WithTriviaFrom(rewritten) ?? rewritten);
        return document.WithSyntaxRoot(edited);
    }

    // What the call orders: the receiver of `x.InTextOrder()`, or the argument of `TextOrderExtensions.InTextOrder(x)`.
    private static ExpressionSyntax? Text(InvocationExpressionSyntax call) =>
        call.Expression switch
        {
            MemberAccessExpressionSyntax { Name.Identifier.ValueText: "InTextOrder" } access when call.ArgumentList.Arguments.Count == 0
                => access.Expression,
            MemberAccessExpressionSyntax { Name.Identifier.ValueText: "InTextOrder" } when call.ArgumentList.Arguments.Count == 1
                => call.ArgumentList.Arguments[0].Expression,
            IdentifierNameSyntax { Identifier.ValueText: "InTextOrder" } when call.ArgumentList.Arguments.Count == 1
                => call.ArgumentList.Arguments[0].Expression,
            _ => null,
        };
}
