using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK372: `builder.Services.AddRask(…)` becomes `builder.AddRask(…)`, every argument as it was. Offered
// only where the call is a statement of its own — the two return different things (the collection, the builder), so a
// chain going on from the collection's would stop compiling.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BuilderAddRaskCodeFixProvider))]
[Shared]
public sealed class BuilderAddRaskCodeFixProvider : RaskCodeFixProvider<MemberAccessExpressionSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK372"];

    protected override string Title => "Call AddRask on the builder";

    protected override string EquivalenceKey => "RASK372_BuilderAddRask";

    protected override Task<bool> CanFixAsync(CodeFixContext context, MemberAccessExpressionSyntax node) =>
        Task.FromResult(node is { Expression: MemberAccessExpressionSyntax, Parent: InvocationExpressionSyntax { Parent: ExpressionStatementSyntax } });

    protected override Task<Document> FixAsync(
        Document document, MemberAccessExpressionSyntax node, CancellationToken cancellationToken) =>
        node.Expression is MemberAccessExpressionSyntax services
            ? ReplaceNodeAsync(document, node, node.WithExpression(services.Expression), cancellationToken)
            : Task.FromResult(document);
}
