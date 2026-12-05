using System.Collections.Generic;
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

// Quick-fix for RASK261 (a component runs an aggregate's method). `driver.Rename(name);` becomes
// `await Driver.Rename(driver.Id, driver.Version, name);` — the version only when the entry takes one. Offered only for a
// statement of its own in an async method or lambda, where the await keeps the meaning.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(EntryCallCodeFixProvider))]
[Shared]
public sealed class EntryCallCodeFixProvider : CodeFixProvider
{
    // The analyzer's property keys (Rask.Batteries.Generators' QueryAnalyzer), repeated: this assembly cannot reference it.
    private const string AggregateProperty = "Aggregate";
    private const string VersionProperty = "Version";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK261"];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null ||
            !diagnostic.Properties.TryGetValue(AggregateProperty, out var aggregate) || aggregate is null ||
            root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<InvocationExpressionSyntax>() is not
            {
                Expression: MemberAccessExpressionSyntax { Expression: var receiver, Name: SimpleNameSyntax method },
                Parent: ExpressionStatementSyntax statement,
            } call ||
            !InAsync(statement))
        {
            return;
        }

        var arguments = new List<ArgumentSyntax> { Argument(Member(receiver, "Id")) };
        if (diagnostic.Properties.ContainsKey(VersionProperty))
        {
            arguments.Add(Argument(Member(receiver, "Version")));
        }

        arguments.AddRange(call.ArgumentList.Arguments);
        var entry = ExpressionStatement(AwaitExpression(InvocationExpression(
                MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, IdentifierName(aggregate), method.WithoutTrivia()),
                ArgumentList(SeparatedList(arguments)))))
            .NormalizeWhitespace(eol: "\n")
            .WithTriviaFrom(statement);

        context.RegisterCodeFix(
            CodeAction.Create(
                "Write through the entry",
                _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(statement, entry))),
                "RASK261_Entry"),
            diagnostic);
    }

    private static MemberAccessExpressionSyntax Member(ExpressionSyntax receiver, string name) =>
        MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, receiver.WithoutTrivia(), IdentifierName(name));

    // The nearest method, local function or lambda the statement runs in is async.
    private static bool InAsync(SyntaxNode statement) =>
        statement.Ancestors().FirstOrDefault(static a => a is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax or AccessorDeclarationSyntax) switch
        {
            MethodDeclarationSyntax method => method.Modifiers.Any(SyntaxKind.AsyncKeyword),
            LocalFunctionStatementSyntax local => local.Modifiers.Any(SyntaxKind.AsyncKeyword),
            AnonymousFunctionExpressionSyntax lambda => lambda.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword),
            _ => false,
        };
}
