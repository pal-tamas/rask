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
///     RASK150 — a required value object's placeholder initializer goes: <c>= DriverName.Create("Unknown");</c> is
///     deleted on a private or init setter (CS8618 is suppressed there, and RASK198 checks the factories set it), and
///     becomes <c>= null!</c> on a public one.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(PlaceholderValueObjectCodeFixProvider))]
[Shared]
public sealed class PlaceholderValueObjectCodeFixProvider : RaskCodeFixProvider<PropertyDeclarationSyntax>
{
    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK150"];

    protected override string Title => "Take the made-up value off";

    protected override string EquivalenceKey => "RASK150_NoValueYet";

    protected override Task<bool> CanFixAsync(CodeFixContext context, PropertyDeclarationSyntax node) =>
        Task.FromResult(node.Initializer is not null);

    protected override async Task<Document> FixAsync(Document document, PropertyDeclarationSyntax node, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        var removes = model?.GetDeclaredSymbol(node, cancellationToken) is { SetMethod: { } setter } &&
                      (setter.IsInitOnly || setter.DeclaredAccessibility == Accessibility.Private);
        var initializer = node.Initializer!;
        var fixedNode = removes
            ? PropertyInitializer.Removed(node)
            : node.WithInitializer(initializer.WithValue(
                PostfixUnaryExpression(SyntaxKind.SuppressNullableWarningExpression, LiteralExpression(SyntaxKind.NullLiteralExpression))
                    .WithTriviaFrom(initializer.Value)));
        return await ReplaceNodeAsync(document, node, fixedNode, cancellationToken).ConfigureAwait(false);
    }
}
