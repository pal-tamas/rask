using System.Collections.Immutable;
using System.Composition;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK241: `[Route("/drivers/{id:guid}")]` → `[Route("/drivers/{id}")]` — every constraint of the template
// cut off its segment, the `?` of an optional one kept. Only a template written as a string literal is rewritten.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(RouteConstraintCodeFixProvider))]
[Shared]
public sealed class RouteConstraintCodeFixProvider : RaskCodeFixProvider<AttributeSyntax>
{
    private static readonly Regex Constraint = new(@"\{(?<name>[^{}:?]+):[^{}?]*(?<optional>\??)\}", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, System.TimeSpan.FromSeconds(1));

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ImmutableArray.Create("RASK241");

    protected override string Title => "Drop the segment's constraint: its property's type says it";

    protected override string EquivalenceKey => "RASK241_DropConstraint";

    protected override Task<bool> CanFixAsync(CodeFixContext context, AttributeSyntax node) =>
        Task.FromResult(Template(node) is not null);

    protected override Task<Document> FixAsync(Document document, AttributeSyntax node, CancellationToken cancellationToken)
    {
        var literal = Template(node)!;
        var rewritten = Constraint.Replace(literal.Token.ValueText, "{${name}${optional}}");
        var replacement = SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(rewritten))
            .WithTriviaFrom(literal);
        return ReplaceNodeAsync(document, literal, replacement, cancellationToken);
    }

    private static LiteralExpressionSyntax? Template(AttributeSyntax node) =>
        node.ArgumentList?.Arguments is { Count: > 0 } arguments
        && arguments[0].Expression is LiteralExpressionSyntax literal
        && literal.IsKind(SyntaxKind.StringLiteralExpression)
            ? literal
            : null;
}
