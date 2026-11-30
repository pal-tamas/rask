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

/// <summary>
///     RASK197 — a unique index on a tenant's aggregate that leaves the tenant out gets the tenant column first:
///     <c>HasIndex(x =&gt; x.Name)</c> → <c>HasIndex(x =&gt; new { x.TenantId, x.Name })</c>, an anonymous type has it
///     prepended, and a list of names has <c>"TenantId"</c> put before them. On an <c>IBelongsToTenantThrough</c>
///     aggregate the column is the key its tenant is read through.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(TenantlessUniqueCodeFixProvider))]
[Shared]
public sealed class TenantlessUniqueCodeFixProvider : CodeFixProvider
{
    // Mirror TenantlessUniqueAnalyzer.ColumnProperty and ModelTypes.NoFixProperty in Rask.Batteries.Generators, which
    // this assembly cannot reference.
    private const string ColumnProperty = "TenantColumn";
    private const string NoFixProperty = "RaskNoFix";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK197"];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        if (!diagnostic.Properties.TryGetValue(ColumnProperty, out var column) || column is null ||
            diagnostic.Properties.ContainsKey(NoFixProperty))
        {
            return;
        }

        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)
                .FirstAncestorOrSelf<ArgumentListSyntax>() is not { Arguments.Count: > 0 } list ||
            Prepended(list, column) is not { } fixedList)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                $"Put {column} first", _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(list, fixedList))),
                "RASK197_TenantFirst"),
            diagnostic);
    }

    // The argument list with the column first: in the lambda's columns, or as a name before the others. Null when the
    // columns are written in a shape this does not rewrite.
    private static ArgumentListSyntax? Prepended(ArgumentListSyntax list, string column)
    {
        switch (list.Arguments[0].Expression)
        {
            case LiteralExpressionSyntax:
                var name = Argument(LiteralExpression(SyntaxKind.StringLiteralExpression, Literal(column)));
                return list.WithArguments(list.Arguments.Insert(0, name));

            case LambdaExpressionSyntax { ExpressionBody: { } body } lambda when ParameterOf(lambda) is { } parameter:
                var members = body is AnonymousObjectCreationExpressionSyntax anonymous
                    ? anonymous.Initializers.Select(static m => m.WithoutTrivia().ToString())
                    : [body.WithoutTrivia().ToString()];
                var columns = ParseExpression($"new {{ {parameter}.{column}, {string.Join(", ", members)} }}").WithTriviaFrom(body);
                return list.ReplaceNode(body, columns);

            default:
                return null;
        }
    }

    private static string? ParameterOf(LambdaExpressionSyntax lambda) => lambda switch
    {
        SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText,
        ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1 } parenthesized =>
            parenthesized.ParameterList.Parameters[0].Identifier.ValueText,
        _ => null,
    };
}
