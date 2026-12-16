using System;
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

namespace Rask.Generators.CodeFixes;

// Quick-fix for RASK296: `b.Computed(f => f.CountedAt, f => f.ModifiedPistol ?? f.Pistol);` over
// `public References<Pistol> CountedAt { get; private set; }` becomes the getter
// `public References<Pistol> CountedAt => ModifiedPistol ?? Pistol;`, and the line goes. Offered where the declaration is a
// statement of its own and the property an auto-property of this solution; a chained declaration is the author's to split.
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ComputedReferenceCodeFixProvider))]
[Shared]
public sealed class ComputedReferenceCodeFixProvider : CodeFixProvider
{
    private const string Id = "RASK296";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = [Id];

    public override FixAllProvider? GetFixAllProvider() => null;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        foreach (var diagnostic in context.Diagnostics)
        {
            if (root?.FindNode(diagnostic.Location.SourceSpan).FirstAncestorOrSelf<InvocationExpressionSyntax>() is { } call &&
                model is not null &&
                Plan(context.Document.Project.Solution, call, model, context.CancellationToken) is { } plan)
            {
                context.RegisterCodeFix(
                    CodeAction.Create(
                        $"Make {plan.Property.Identifier.ValueText} a computed getter",
                        ct => ApplyAsync(context.Document.Project.Solution, context.Document.Id, plan, ct),
                        Id + "_Getter"),
                    diagnostic);
            }
        }
    }

    private static FixPlan? Plan(Solution solution, InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken)
    {
        if (call.Parent is not ExpressionStatementSyntax statement ||
            call.ArgumentList.Arguments is not { Count: 2 } arguments ||
            arguments[0].Expression is not SimpleLambdaExpressionSyntax { ExpressionBody: MemberAccessExpressionSyntax picked } ||
            arguments[1].Expression is not SimpleLambdaExpressionSyntax { ExpressionBody: { } value } lambda ||
            model.GetSymbolInfo(picked, cancellationToken).Symbol is not IPropertySymbol property ||
            property.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellationToken) is not PropertyDeclarationSyntax declaration ||
            declaration.AccessorList is null ||
            solution.GetDocumentId(declaration.SyntaxTree) is not { } declared ||
            model.GetTypeInfo(value, cancellationToken).Type is not INamedTypeSymbol type)
        {
            return null;
        }

        var optional = type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
        var reference = optional ? (INamedTypeSymbol)type.TypeArguments[0] : type;
        if (reference is not { Name: "References", TypeArguments.Length: 1 })
        {
            return null;
        }

        var parameter = lambda.Parameter.Identifier.ValueText;
        var body = value.ReplaceNodes(
            value.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>()
                .Where(m => m.Expression is IdentifierNameSyntax { Identifier.ValueText: var name } && string.Equals(name, parameter, StringComparison.Ordinal)),
            static (original, _) => original.Name.WithTriviaFrom(original));
        var typeName = "References<" + reference.TypeArguments[0].Name + ">" + (optional ? "?" : "");

        return new FixPlan(declared, declaration, statement, body.WithoutTrivia(), typeName);
    }

    private static async Task<Solution> ApplyAsync(Solution solution, DocumentId calling, FixPlan plan, CancellationToken cancellationToken)
    {
        var getter = plan.Property
            .WithType(SyntaxFactory.ParseTypeName(plan.TypeName).WithTriviaFrom(plan.Property.Type))
            .WithAccessorList(null)
            .WithInitializer(null)
            .WithExpressionBody(SyntaxFactory.ArrowExpressionClause(plan.Body)
                .WithArrowToken(SyntaxFactory.Token(SyntaxKind.EqualsGreaterThanToken).WithLeadingTrivia(SyntaxFactory.Space).WithTrailingTrivia(SyntaxFactory.Space)))
            .WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken).WithTrailingTrivia(plan.Property.GetTrailingTrivia()));
        getter = getter.WithIdentifier(getter.Identifier.WithTrailingTrivia());

        if (plan.Declared == calling)
        {
            var document = solution.GetDocument(calling)!;
            var root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
            var both = root.TrackNodes(plan.Property, plan.Statement);
            both = both.ReplaceNode(both.GetCurrentNode(plan.Property)!, getter);
            both = both.RemoveNode(both.GetCurrentNode(plan.Statement)!, SyntaxRemoveOptions.KeepNoTrivia)!;
            return solution.WithDocumentSyntaxRoot(calling, both);
        }

        var callingRoot = (await solution.GetDocument(calling)!.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
        solution = solution.WithDocumentSyntaxRoot(calling, callingRoot.RemoveNode(plan.Statement, SyntaxRemoveOptions.KeepNoTrivia)!);
        var declaredRoot = (await solution.GetDocument(plan.Declared)!.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
        return solution.WithDocumentSyntaxRoot(plan.Declared, declaredRoot.ReplaceNode(plan.Property, getter));
    }

    private sealed class FixPlan(
        DocumentId declared, PropertyDeclarationSyntax property, ExpressionStatementSyntax statement, ExpressionSyntax body, string typeName)
    {
        public DocumentId Declared { get; } = declared;

        public PropertyDeclarationSyntax Property { get; } = property;

        public ExpressionStatementSyntax Statement { get; } = statement;

        public ExpressionSyntax Body { get; } = body;

        public string TypeName { get; } = typeName;
    }
}
