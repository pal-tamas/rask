using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK203 — renames an aggregate's or an entity's <c>Validate()</c> / <c>ValidateDelete()</c> to the override of its
///     base Rask asks: <c>protected override async IAsyncEnumerable&lt;Problem&gt; Rules()</c> (<c>DeletionRules()</c>),
///     the body kept as written — a sync one needs no await.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RuleOverrideCodeFixProvider))]
[Shared]
public sealed class RuleOverrideCodeFixProvider : RaskCodeFixProvider<MethodDeclarationSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK203"];

    protected override string Title => "Make it the override Rask asks";

    protected override string EquivalenceKey => "RASK203_RuleOverride";

    protected override Task<Document> FixAsync(Document document, MethodDeclarationSyntax node, CancellationToken cancellationToken)
    {
        var name = string.Equals(node.Identifier.ValueText, "ValidateDelete", System.StringComparison.Ordinal) ? "DeletionRules" : "Rules";
        var lead = node.Modifiers.Count > 0 ? node.Modifiers[0].LeadingTrivia : node.ReturnType.GetLeadingTrivia();

        // An iterator body yields the same whether it is sync or awaited, so it is kept as written.
        var rewritten = node
            .WithModifiers(SyntaxFactory.TokenList(
                SyntaxFactory.Token(SyntaxKind.ProtectedKeyword).WithLeadingTrivia(lead).WithTrailingTrivia(SyntaxFactory.Space),
                SyntaxFactory.Token(SyntaxKind.OverrideKeyword).WithTrailingTrivia(SyntaxFactory.Space),
                SyntaxFactory.Token(SyntaxKind.AsyncKeyword).WithTrailingTrivia(SyntaxFactory.Space)))
            .WithReturnType(SyntaxFactory.ParseTypeName("IAsyncEnumerable<Problem>").WithTrailingTrivia(SyntaxFactory.Space))
            .WithIdentifier(SyntaxFactory.Identifier(name).WithTrailingTrivia(node.Identifier.TrailingTrivia));

        return ReplaceNodeAsync(document, node, rewritten, cancellationToken);
    }
}
