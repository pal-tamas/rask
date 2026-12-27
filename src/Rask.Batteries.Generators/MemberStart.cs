using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Batteries.Generators;

/// <summary>Where a stored member starts: what its property's initializer says.</summary>
/// <param name="Stated">
///     Whether the initializer gives it a value, so a create may leave the member out. <c>null!</c>, <c>default</c> and an
///     empty text only quiet the compiler: they are no value.
/// </param>
/// <param name="Code">The C# of that value where generated code can say it again, or null where it cannot.</param>
internal readonly record struct MemberStart(bool Stated, string? Code)
{
    /// <summary>Reads the initializer of <paramref name="property" />; none is read of a type compiled elsewhere.</summary>
    /// <param name="property">The stored member.</param>
    /// <param name="compilation">The compilation its source is in.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Where the member starts.</returns>
    public static MemberStart Of(IPropertySymbol property, Compilation compilation, CancellationToken cancellationToken)
    {
        var initializer = property.DeclaringSyntaxReferences
            .Select(reference => reference.GetSyntax(cancellationToken))
            .OfType<PropertyDeclarationSyntax>()
            .Select(static declaration => declaration.Initializer)
            .FirstOrDefault(static found => found is not null);
        if (initializer is null || !compilation.ContainsSyntaxTree(initializer.SyntaxTree))
        {
            return default;
        }

        var model = compilation.GetSemanticModel(initializer.SyntaxTree);
        return new MemberStart(!IsPlaceholder(initializer.Value, model), ModelRegistryGenerator.CodeOf(property, initializer, model));
    }

    // `null!`, `default!`, `""`, `string.Empty`, and a value object made of nothing but those: `new("")`.
    private static bool IsPlaceholder(ExpressionSyntax expression, SemanticModel model) => expression switch
    {
        ParenthesizedExpressionSyntax inner => IsPlaceholder(inner.Expression, model),
        PostfixUnaryExpressionSyntax inner when inner.IsKind(SyntaxKind.SuppressNullableWarningExpression) => IsPlaceholder(inner.Operand, model),
        DefaultExpressionSyntax => true,
        LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.DefaultLiteralExpression) => true,
        InvocationExpressionSyntax call => IsMadeOfNothing(call.ArgumentList, model),
        BaseObjectCreationExpressionSyntax { Initializer: null } creation => IsMadeOfNothing(creation.ArgumentList, model),
        _ => model.GetConstantValue(expression) is { HasValue: true, Value: null or "" } ||
             model.GetSymbolInfo(expression).Symbol is IFieldSymbol { Name: "Empty", ContainingType.SpecialType: SpecialType.System_String },
    };

    private static bool IsMadeOfNothing(ArgumentListSyntax? arguments, SemanticModel model) =>
        arguments is { Arguments.Count: > 0 } && arguments.Arguments.All(argument => IsPlaceholder(argument.Expression, model));
}
