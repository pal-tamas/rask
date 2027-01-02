using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

/// <summary>
///     What a type's <c>?</c> says, read one way by every generator and analyzer: <c>string?</c> and <c>int?</c> alike
///     are nullable, and both stand for the type without it.
/// </summary>
internal static class NullableShape
{
    /// <summary>Whether <paramref name="type" /> admits null by its <c>?</c>: an annotated reference or a <c>Nullable&lt;T&gt;</c>.</summary>
    /// <param name="type">The type as declared.</param>
    /// <returns>Whether it is declared nullable.</returns>
    public static bool IsNullable(ITypeSymbol type) =>
        type.NullableAnnotation == NullableAnnotation.Annotated ||
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };

    /// <summary>The type without its <c>?</c>: <c>T</c> for a <c>Nullable&lt;T&gt;</c>, the unannotated reference otherwise.</summary>
    /// <param name="type">The type as declared.</param>
    /// <returns>The type it holds when it is not null.</returns>
    public static ITypeSymbol Underlying(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
}
