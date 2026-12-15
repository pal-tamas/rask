using System.Collections.Immutable;
using System.Composition;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK368 (Rask's retired Timestamp): write Moment in its place — the same members, the same column and
// wire — so `Timestamp.Now` is `Moment.Now` and `public Timestamp? DeletedAt` is `public Moment? DeletedAt`. Fix all
// puts a whole document, project or solution right in one pass.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RetiredTimestampCodeFixProvider))]
[Shared]
public sealed class RetiredTimestampCodeFixProvider : CodeFixProvider
{
    private const string EquivalenceKey = "RASK368_Moment";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create("RASK368");

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not IdentifierNameSyntax name)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                "Write Moment in place of Timestamp",
                _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(name, Moment(name)))),
                EquivalenceKey),
            diagnostic);
    }

    private static IdentifierNameSyntax Moment(IdentifierNameSyntax name) =>
        SyntaxFactory.IdentifierName(SyntaxFactory.Identifier(name.Identifier.LeadingTrivia, "Moment", name.Identifier.TrailingTrivia));
}
