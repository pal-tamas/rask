using System;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK263 (an On only reloads a query). `void On(PumpBoardChanged e) => Statuses.Reload();` goes, and
// `Query<…> Statuses => Query(() => board.Statuses());` becomes `… => Query(() => board.Statuses()).On<PumpBoardChanged>();`.
// Offered only when the query is an expression-bodied property of the same declaration.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ReloadOnCodeFixProvider))]
[Shared]
public sealed class ReloadOnCodeFixProvider : CodeFixProvider
{
    // The analyzer's property keys (Rask.Batteries.Generators' QueryAnalyzer), repeated: this assembly cannot reference it.
    private const string QueryProperty = "Query";
    private const string EventProperty = "Event";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK263"];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics[0];
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null ||
            !diagnostic.Properties.TryGetValue(QueryProperty, out var query) || query is null ||
            !diagnostic.Properties.TryGetValue(EventProperty, out var e) || e is null ||
            root.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<MethodDeclarationSyntax>() is not { Parent: TypeDeclarationSyntax holder } on ||
            holder.Members.OfType<PropertyDeclarationSyntax>().FirstOrDefault(p => string.Equals(p.Identifier.ValueText, query, StringComparison.Ordinal)) is not
                { ExpressionBody.Expression: var declared })
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                "Say it on the query: .On<" + e + ">()",
                _ =>
                {
                    // Appended to the query as written, so a query laid out over lines keeps its layout.
                    var heard = ParseExpression(declared.WithoutTrivia().ToFullString() + ".On<" + e + ">()")
                        .WithTriviaFrom(declared);
                    var updated = holder.ReplaceNode(declared, heard);
                    var gone = updated.Members.OfType<MethodDeclarationSyntax>()
                        .First(m => string.Equals(m.Identifier.ValueText, "On", StringComparison.Ordinal) && m.ParameterList.IsEquivalentTo(on.ParameterList));
                    updated = updated.RemoveNode(gone, SyntaxRemoveOptions.KeepNoTrivia)!;
                    return Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(holder, updated)));
                },
                "RASK263_OnOnQuery"),
            diagnostic);
    }
}
