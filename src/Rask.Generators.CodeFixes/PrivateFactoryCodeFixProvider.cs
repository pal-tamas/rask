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
///     RASK173 — an aggregate's factory that is not private: the fix makes it private, so <c>X.Create(…)</c> reaches the
///     generated entry that builds, checks and saves it.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(PrivateFactoryCodeFixProvider))]
[Shared]
public sealed class PrivateFactoryCodeFixProvider : RaskCodeFixProvider<MethodDeclarationSyntax>
{
    private static readonly SyntaxKind[] Accessibility =
    [
        SyntaxKind.PublicKeyword, SyntaxKind.InternalKeyword, SyntaxKind.ProtectedKeyword, SyntaxKind.PrivateKeyword,
    ];

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK173"];

    protected override string Title => "Make the factory private";

    protected override string EquivalenceKey => "RASK173";

    protected override Task<Document> FixAsync(Document document, MethodDeclarationSyntax node, CancellationToken cancellationToken)
    {
        var kept = node.Modifiers.Where(static m => !Accessibility.Any(k => m.IsKind(k))).ToList();
        var leading = node.Modifiers.Count > 0 ? node.Modifiers[0].LeadingTrivia : node.GetLeadingTrivia();
        var modifiers = TokenList(new[] { Token(leading, SyntaxKind.PrivateKeyword, TriviaList(Space)) }
            .Concat(kept.Select(static (m, i) => i == 0 ? m.WithLeadingTrivia() : m)));
        var rewritten = node.Modifiers.Count > 0
            ? node.WithModifiers(modifiers)
            : node.WithoutLeadingTrivia().WithModifiers(modifiers);
        return ReplaceNodeAsync(document, node, rewritten, cancellationToken);
    }
}
