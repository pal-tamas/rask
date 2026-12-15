using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>
///     RASK369 — a <c>[Required]</c> or a <c>[DataType]</c> Rask no longer asks comes off the member. A
///     <c>[Required] public CompanyId? Company</c> becomes <c>public CompanyId Company</c>: a value type, a typed id or a
///     value object held without <c>?</c> is required by its type.
/// </summary>
/// <remarks>
///     Offered only for the two attributes whose removal loses no rule a value object would keep: a <c>[Required]</c>,
///     whose rule the member's type then states, and a <c>[DataType]</c>, which only hinted at the input. A length, a range
///     or a pattern becomes a value object instead (<see cref="ValueObjectFromRulesCodeFixProvider" />); a rule of any
///     other kind is the author's to move into <c>Rules()</c>.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ValidationAttributeCodeFixProvider))]
[Shared]
public sealed class ValidationAttributeCodeFixProvider : RaskCodeFixProvider<AttributeSyntax>
{
    // Kept in step with ValidationAttributeAnalyzer.AttributeKey, which this assembly cannot reference.
    private const string AttributeKey = "Attribute";

    public override ImmutableArray<string> FixableDiagnosticIds { get; } = ["RASK369"];

    protected override string Title => "Remove the attribute Rask no longer asks";

    protected override string EquivalenceKey => "RASK369_RemoveAttribute";

    protected override Task<bool> CanFixAsync(CodeFixContext context, AttributeSyntax node) =>
        Task.FromResult(
            context.Diagnostics[0].Properties.TryGetValue(AttributeKey, out var name) &&
            name is "Required" or "DataType" &&
            AttributeRemoval.Without(node) is not null);

    protected override async Task<Document> FixAsync(Document document, AttributeSyntax node, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (root is null || model is null || node.Parent?.Parent is not MemberDeclarationSyntax member)
        {
            return document;
        }

        var required = model.GetTypeInfo(node, cancellationToken).Type is { Name: "RequiredAttribute" };
        var tracked = root.TrackNodes(node, member);
        var current = tracked.GetCurrentNode(node)!;
        if (AttributeRemoval.Without(current) is not { } edit)
        {
            return document;
        }

        var rewritten = tracked.ReplaceNode(edit.Old, edit.New);
        if (required && rewritten.GetCurrentNode(member) is PropertyDeclarationSyntax { Type: NullableTypeSyntax optional } property &&
            HeldWithoutQuestionMark(model, member, cancellationToken))
        {
            rewritten = rewritten.ReplaceNode(property, property.WithType(optional.ElementType.WithTriviaFrom(optional)));
        }

        return document.WithSyntaxRoot(rewritten);
    }

    // Whether the property's type, without its `?`, is required by itself: a value type (a typed id, DateOnly, int) or a
    // Rask value object. A plain string or another reference type stays as it is: only the attribute goes.
    private static bool HeldWithoutQuestionMark(SemanticModel model, MemberDeclarationSyntax member, CancellationToken cancellationToken)
    {
        if (model.GetDeclaredSymbol(member, cancellationToken) is not IPropertySymbol property)
        {
            return false;
        }

        if (property.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T })
        {
            return true;
        }

        for (var current = property.Type.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Value", ContainingNamespace: { Name: "Values", ContainingNamespace.Name: "Rask" } })
            {
                return true;
            }
        }

        return false;
    }
}
