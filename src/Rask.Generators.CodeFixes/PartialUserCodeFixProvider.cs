using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK240 — the app's user gains the <c>partial</c> its generated sign-in members need:
///     <c>public sealed class User : Aggregate&lt;UserId&gt;, IUser</c> becomes <c>public sealed partial class User : …</c>.
///     RASK361 — an aggregate whose opener takes the generated <c>CreateRequest</c> or <c>UpdateRequest</c> gains the
///     <c>partial</c> the request is nested in by (Fix all).
///     RASK376 — an aggregate holding a <c>ReferencesMany</c> gains the <c>partial</c> the set's generated row type is
///     nested in (Fix all); the set's other refusals are the author's to settle.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(PartialUserCodeFixProvider))]
[Shared]
public sealed class PartialUserCodeFixProvider : RaskCodeFixProvider<ClassDeclarationSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK240", "RASK361", "RASK376"];

    protected override string Title => "Make it partial";

    protected override string EquivalenceKey => "RASK240_Partial";

    protected override Task<bool> CanFixAsync(CodeFixContext context, ClassDeclarationSyntax node) =>
        Task.FromResult(!node.Modifiers.Any(SyntaxKind.PartialKeyword));

    protected override Task<Document> FixAsync(Document document, ClassDeclarationSyntax node, CancellationToken cancellationToken) =>
        ReplaceNodeAsync(document, node, WithPartial(node), cancellationToken);

    // `partial` goes last, right before `class`, where C# requires it; a class with no modifiers keeps its leading trivia.
    private static ClassDeclarationSyntax WithPartial(ClassDeclarationSyntax node)
    {
        var partial = Token(SyntaxKind.PartialKeyword).WithTrailingTrivia(Space);
        if (node.Modifiers.Count == 0)
        {
            return node
                .WithModifiers(TokenList(partial.WithLeadingTrivia(node.Keyword.LeadingTrivia)))
                .WithKeyword(node.Keyword.WithLeadingTrivia());
        }

        return node.WithModifiers(node.Modifiers.Add(partial));
    }
}
