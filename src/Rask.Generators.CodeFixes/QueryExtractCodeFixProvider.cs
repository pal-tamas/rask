using System;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK260 (data read in Render). `await Driver.Where(d => d.Active).Count()` in Render becomes
// `DriverCount.Data`, and the component gains `private Query<int> DriverCount => Query(() => Driver.Where(d => d.Active).Count());`
// before the member the read was in. Offered only when the analyzer could name the type the read gives and the read
// takes no local or parameter along (it says so by setting the Type property).
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(QueryExtractCodeFixProvider))]
[Shared]
public sealed class QueryExtractCodeFixProvider : CodeFixProvider
{
    // The analyzer's property keys (Rask.Batteries.Generators' QueryAnalyzer), repeated: this assembly cannot reference it.
    private const string NameProperty = "Name";
    private const string TypeProperty = "Type";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK260"];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null ||
            !diagnostic.Properties.TryGetValue(NameProperty, out var name) || name is null ||
            !diagnostic.Properties.TryGetValue(TypeProperty, out var type) || type is null ||
            root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not ExpressionSyntax found ||
            Read(found, diagnostic.Location.SourceSpan) is not { } read ||
            read.FirstAncestorOrSelf<MemberDeclarationSyntax>() is not { Parent: TypeDeclarationSyntax holder } member)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                "Extract into a Query",
                _ => Task.FromResult(context.Document.WithSyntaxRoot(Fix(root, read, member, holder, name, type))),
                "RASK260_ExtractQuery"),
            diagnostic);
    }

    // The expression the diagnostic covers, exactly.
    private static ExpressionSyntax? Read(ExpressionSyntax found, Microsoft.CodeAnalysis.Text.TextSpan span) =>
        found.AncestorsAndSelf().OfType<ExpressionSyntax>().FirstOrDefault(e => e.Span == span);

    private static SyntaxNode Fix(SyntaxNode root, ExpressionSyntax read, MemberDeclarationSyntax member, TypeDeclarationSyntax holder, string name, string type)
    {
        var body = (read is AwaitExpressionSyntax awaited ? awaited.Expression : read).WithoutTrivia();
        var query = PropertyDeclaration(
                GenericName(Identifier("Query"), TypeArgumentList(SingletonSeparatedList(ParseTypeName(type)))),
                Identifier(name))
            .AddModifiers(Token(SyntaxKind.PrivateKeyword))
            .WithExpressionBody(ArrowExpressionClause(InvocationExpression(
                IdentifierName("Query"),
                ArgumentList(SingletonSeparatedList(Argument(ParenthesizedLambdaExpression(body)))))))
            .WithSemicolonToken(Token(SyntaxKind.SemicolonToken))
            .NormalizeWhitespace(eol: "\n")
            .WithTrailingTrivia(EndOfLine("\n"), EndOfLine("\n"));

        var shown = MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, IdentifierName(name), IdentifierName("Data"))
            .WithTriviaFrom(read);
        var updated = holder.ReplaceNode(read, shown);
        var at = updated.Members.IndexOf(m => m.SpanStart == member.SpanStart);
        updated = updated.WithMembers(updated.Members.Insert(Math.Max(at, 0), query.WithLeadingTrivia(member.GetLeadingTrivia())));
        return root.ReplaceNode(holder, updated);
    }
}
