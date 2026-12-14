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
///     await): <c>Rules()</c> / <c>Validate()</c> → <c>protected override async IAsyncEnumerable&lt;Problem&gt; Saving()</c>,
///     <c>ChangeRules()</c> → <c>Updating(Changes changed)</c>, its <c>IsChanged(…)</c> asked of <c>changed</c>,
///     <c>DeletionRules()</c> / <c>ValidateDelete()</c> → <c>Deleting()</c>. A <c>Rules()</c> that asks <c>IsNew</c> or
///     <c>IsChanged(…)</c> is split into <c>Saving()</c>, <c>Creating()</c> and <c>Updating(Changes changed)</c> where that is
///     mechanical (<see cref="RuleSplit" />); what is not is left in place for RASK230 to point at.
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

        context.RegisterCodeFix(
            CodeAction.Create("Make it the hook Rask asks", ct => FixAsync(context.Document, node, hook, ct), EquivalenceKey),
            diagnostic);
    }

    private static async Task<Document> FixAsync(Document document, MethodDeclarationSyntax node, string hook, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (root is null || model is null)
        {
            return document;
        }

        if (string.Equals(hook, "Saving", System.StringComparison.Ordinal) && Split(node, model, cancellationToken) is { } split)
        {
            return await Formatter.FormatAsync(document.WithSyntaxRoot(root.ReplaceNode(node, split)), Formatter.Annotation, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        var renamed = Hook(node, hook);
        if (string.Equals(hook, "Updating", System.StringComparison.Ordinal) &&
            node.Body is { } body && RuleSplit.AskedOfChanged(body, model, cancellationToken) is { } asked)
        {
            renamed = renamed.WithBody(asked);
        }

        return document.WithSyntaxRoot(root.ReplaceNode(node, renamed));
    }

    // A Rules() that asks IsNew or IsChanged(…), split by the path each rule is about; null when it cannot be split.
    private static IEnumerable<MemberDeclarationSyntax>? Split(MethodDeclarationSyntax node, SemanticModel model, CancellationToken cancellationToken)
    {
        if (node.Parent is not TypeDeclarationSyntax type || !RuleSplit.AsksTheSave(node))
        {
            return null;
        }

        var taken = new HashSet<string>(
            type.Members.OfType<MethodDeclarationSyntax>().Where(m => m != node).Select(static m => m.Identifier.ValueText),
            System.StringComparer.Ordinal);
        return RuleSplit.Of(node, model, taken, cancellationToken)?.Members(node);
    }

    // The method under the hook's name: protected override async IAsyncEnumerable<Problem>, its body kept — Updating told
    // what changes.
    internal static MethodDeclarationSyntax Hook(MethodDeclarationSyntax node, string name)
    {
        var lead = node.Modifiers.Count > 0 ? node.Modifiers[0].LeadingTrivia : node.ReturnType.GetLeadingTrivia();
        var hooked = node
            .WithModifiers(SyntaxFactory.TokenList(
                SyntaxFactory.Token(SyntaxKind.ProtectedKeyword).WithLeadingTrivia(lead).WithTrailingTrivia(SyntaxFactory.Space),
                SyntaxFactory.Token(SyntaxKind.OverrideKeyword).WithTrailingTrivia(SyntaxFactory.Space),
                SyntaxFactory.Token(SyntaxKind.AsyncKeyword).WithTrailingTrivia(SyntaxFactory.Space)))
            .WithReturnType(SyntaxFactory.ParseTypeName("IAsyncEnumerable<Problem>").WithTrailingTrivia(SyntaxFactory.Space))
            .WithIdentifier(SyntaxFactory.Identifier(name));

        return string.Equals(name, "Updating", System.StringComparison.Ordinal)
            ? hooked.WithParameterList(SyntaxFactory.ParseParameterList("(Changes changed)").WithTrailingTrivia(node.ParameterList.GetTrailingTrivia()))
            : hooked.WithParameterList(node.ParameterList);
    }
}
