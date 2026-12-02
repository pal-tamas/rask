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
using Microsoft.CodeAnalysis.Formatting;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK203 — makes a rule method under a retired name the hook Rask asks, the body kept as written (a sync one needs no
///     await): an entity's <c>Rules()</c> / <c>Validate()</c> → <c>protected override async IAsyncEnumerable&lt;Problem&gt;
///     Saving()</c>, an aggregate's <c>DeletionRules()</c> / <c>ValidateDelete()</c> → <c>Deleting()</c>, a value object's
///     <c>Rules()</c> → <c>Creating()</c>. An aggregate's rules that ask <c>IsNew</c> or <c>IsChanged(…)</c> are split
///     into <c>Creating()</c> and <c>Updating(Changes changed)</c> where that is mechanical (<see cref="RuleSplit" />); what
///     is not is left in <c>Saving()</c> for RASK215 to point at.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RuleOverrideCodeFixProvider))]
[Shared]
public sealed class RuleOverrideCodeFixProvider : CodeFixProvider
{
    private const string EquivalenceKey = "RASK203_RuleOverride";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK203"];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var diagnostic = context.Diagnostics[0];
        if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)
                .FirstAncestorOrSelf<MethodDeclarationSyntax>() is not { } node ||
            !diagnostic.Properties.TryGetValue("Hook", out var hook) || hook is null)
        {
            return;
        }

        var valueObject = diagnostic.Properties.ContainsKey("ValueObject");
        var aggregate = diagnostic.Properties.ContainsKey("Aggregate");
        context.RegisterCodeFix(
            CodeAction.Create(
                "Make it the hook Rask asks",
                ct => FixAsync(context.Document, node, hook, valueObject, aggregate, ct),
                EquivalenceKey),
            diagnostic);
    }

    private static async Task<Document> FixAsync(
        Document document, MethodDeclarationSyntax node, string hook, bool valueObject, bool aggregate, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        if (valueObject)
        {
            // A value object's rules stay as they are written, sync and protected: only the name moves.
            var renamed = node.WithIdentifier(SyntaxFactory.Identifier(hook).WithTriviaFrom(node.Identifier));
            return document.WithSyntaxRoot(root.ReplaceNode(node, renamed));
        }

        if (aggregate && string.Equals(hook, "Saving", System.StringComparison.Ordinal) &&
            await SplitAsync(document, node, cancellationToken).ConfigureAwait(false) is { } split)
        {
            var replaced = root.ReplaceNode(node, split);
            return await Formatter.FormatAsync(document.WithSyntaxRoot(replaced), Formatter.Annotation, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        return document.WithSyntaxRoot(root.ReplaceNode(node, Hook(node, hook)));
    }

    private static async Task<IEnumerable<MemberDeclarationSyntax>?> SplitAsync(
        Document document, MethodDeclarationSyntax node, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (model is null || node.Parent is not TypeDeclarationSyntax type || !RuleSplit.AsksTheSave(node))
        {
            return null;
        }

        var taken = new HashSet<string>(type.Members.OfType<MethodDeclarationSyntax>().Select(static m => m.Identifier.ValueText), System.StringComparer.Ordinal);
        return RuleSplit.Of(node, model, taken, cancellationToken) is { } split ? split.Members(node) : null;
    }

    // The method under the hook's name: protected override async IAsyncEnumerable<Problem>, its body kept.
    internal static MethodDeclarationSyntax Hook(MethodDeclarationSyntax node, string name)
    {
        var lead = node.Modifiers.Count > 0 ? node.Modifiers[0].LeadingTrivia : node.ReturnType.GetLeadingTrivia();
        return node
            .WithModifiers(SyntaxFactory.TokenList(
                SyntaxFactory.Token(SyntaxKind.ProtectedKeyword).WithLeadingTrivia(lead).WithTrailingTrivia(SyntaxFactory.Space),
                SyntaxFactory.Token(SyntaxKind.OverrideKeyword).WithTrailingTrivia(SyntaxFactory.Space),
                SyntaxFactory.Token(SyntaxKind.AsyncKeyword).WithTrailingTrivia(SyntaxFactory.Space)))
            .WithReturnType(SyntaxFactory.ParseTypeName("IAsyncEnumerable<Problem>").WithTrailingTrivia(SyntaxFactory.Space))
            .WithIdentifier(SyntaxFactory.Identifier(name).WithTrailingTrivia(node.Identifier.TrailingTrivia));
    }
}
