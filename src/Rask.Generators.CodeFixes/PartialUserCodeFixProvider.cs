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
///     RASK361 — an aggregate whose opener takes the generated <c>CreateRequest</c> or <c>UpdateRequest</c> gains the
///     <c>partial</c> the request is nested in by (Fix all). It once made the app's user partial too (RASK240, retired:
///     the user's account is Rask.Auth's <c>UserAggregate&lt;TKey&gt;</c>, and nothing is generated into it).
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(PartialUserCodeFixProvider))]
[Shared]
public sealed class PartialUserCodeFixProvider : RaskCodeFixProvider<ClassDeclarationSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK361"];

    protected override string Title => "Make it partial";

    protected override string EquivalenceKey => "RASK361_Partial";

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
