using System.Collections.Generic;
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
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK303 — <c>b.Default(x =&gt; x.Limit, 10000);</c> becomes <c>= 10000;</c> on <c>Limit</c>, and a
///     <c>WhenReferenced(…)</c> or <c>WhenMissing(…)</c> goes: a statement of its own whole, one in a chain out of it.
/// </summary>
/// <remarks>Fix all does a document, a project or a solution in one pass.</remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredConfigureLineCodeFixProvider))]
[Shared]
public sealed class RetiredConfigureLineCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK303";
    private const string InitializerProperty = "Initializer";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create(static async (context, document, diagnostics) =>
            await FixAsync(document, diagnostics, context.CancellationToken).ConfigureAwait(false));

    public override Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            var title = diagnostic.Properties.TryGetValue(InitializerProperty, out var initializer) && initializer is not null
                ? "Write '= " + initializer + "' on the property and delete the line"
                : "Delete it: Rask says it";
            context.RegisterCodeFix(CodeAction.Create(title, ct => FixAsync(context.Document, [diagnostic], ct), Id), diagnostic);
        }

        return Task.CompletedTask;
    }

    private static async Task<Document> FixAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var deleted = new List<StatementSyntax>();
        var unchained = new List<InvocationExpressionSyntax>();
        var initialized = new Dictionary<PropertyDeclarationSyntax, string>();
        foreach (var diagnostic in diagnostics)
        {
            if (root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)
                    .FirstAncestorOrSelf<InvocationExpressionSyntax>() is not { Expression: MemberAccessExpressionSyntax access } call)
            {
                continue;
            }

            if (diagnostic.Properties.TryGetValue(InitializerProperty, out var initializer) && initializer is not null)
            {
                if (diagnostic.AdditionalLocations.Count == 1 &&
                    root.FindNode(diagnostic.AdditionalLocations[0].SourceSpan) is PropertyDeclarationSyntax property &&
                    call.Parent is ExpressionStatementSyntax line)
                {
                    initialized[property] = initializer;
                    deleted.Add(line);
                }
            }
            else if (call.Parent is ExpressionStatementSyntax line && IsNothingLeft(access.Expression))
            {
                deleted.Add(line);
            }
            else
            {
                unchained.Add(call);
            }
        }

        return document.WithSyntaxRoot(Fixed(root, deleted, unchained, initialized));
    }

    private static SyntaxNode Fixed(
        SyntaxNode root, List<StatementSyntax> deleted, List<InvocationExpressionSyntax> unchained, Dictionary<PropertyDeclarationSyntax, string> initialized)
    {
        var tracked = root.TrackNodes(deleted.Cast<SyntaxNode>().Concat(unchained).Concat(initialized.Keys));
        foreach (var call in unchained)
        {
            var current = tracked.GetCurrentNode(call)!;
            var receiver = ((MemberAccessExpressionSyntax)current.Expression).Expression;
            tracked = tracked.ReplaceNode(current, receiver.WithTriviaFrom(current));
        }

        foreach (var pair in initialized)
        {
            var current = tracked.GetCurrentNode(pair.Key)!;
            var withValue = current
                .WithInitializer(EqualsValueClause(Token(TriviaList(), SyntaxKind.EqualsToken, TriviaList(Space)), ParseExpression(pair.Value)))
                .WithSemicolonToken(Token(SyntaxKind.SemicolonToken))
                .WithAccessorList(current.AccessorList!.WithTrailingTrivia(Space))
                .WithTrailingTrivia(current.GetTrailingTrivia());
            tracked = tracked.ReplaceNode(current, withValue);
        }

        tracked = tracked.RemoveNodes(
            deleted.Select(s => tracked.GetCurrentNode(s)!).Where(static s => s is not null),
            SyntaxRemoveOptions.KeepNoTrivia | SyntaxRemoveOptions.KeepDirectives)!;
        return tracked;
    }

    // What the line is left with once the call goes: the builder itself, or Rask's Reference(x => x.Y), says nothing.
    private static bool IsNothingLeft(ExpressionSyntax receiver) => receiver switch
    {
        IdentifierNameSyntax => true,
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Reference", Expression: IdentifierNameSyntax } } => true,
        _ => false,
    };
}
