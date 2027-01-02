using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     Whether a plain class is a holder of data that reads better as a positional record:
///     <c>public sealed class ExportRow { public string Plate { get; set; } = null!; }</c> →
///     <c>public sealed record ExportRow(string Plate);</c>. RASK199 offers the conversion on it; the fix then checks
///     every place the class is made and written before it does it.
/// </summary>
/// <remarks>
///     Only the shape is read here: one declaration, no base class, interface, attribute or type parameter, nothing but
///     public auto-properties with a plain <c>get</c> and <c>set</c>/<c>init</c>, no initializer but <c>null!</c> or
///     <c>default!</c>, no documentation the conversion would drop.
/// </remarks>
internal static class RecordShape
{
    /// <summary>Whether <paramref name="type" /> has the shape.</summary>
    public static bool Fits(INamedTypeSymbol type, CancellationToken cancellationToken)
    {
        if (type is not { TypeKind: TypeKind.Class, IsRecord: false, IsStatic: false, IsAbstract: false, IsGenericType: false, Interfaces.Length: 0 } ||
            type.BaseType is not { SpecialType: SpecialType.System_Object } ||
            type.DeclaringSyntaxReferences.Length != 1 ||
            type.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken) is not ClassDeclarationSyntax declaration ||
            declaration.AttributeLists.Count > 0 || declaration.BaseList is not null || declaration.ParameterList is not null ||
            declaration.Modifiers.Any(SyntaxKind.PartialKeyword) || declaration.Members.Count == 0)
        {
            return false;
        }

        return declaration.Members.All(static m => m is PropertyDeclarationSyntax property && IsPlain(property));
    }

    private static bool IsPlain(PropertyDeclarationSyntax property) =>
        property is { AttributeLists.Count: 0, ExpressionBody: null, AccessorList.Accessors.Count: 2 } &&
        property.Modifiers.Count == 1 && property.Modifiers[0].IsKind(SyntaxKind.PublicKeyword) &&
        (property.Initializer is null || FactorySetMembers.IsNullForgiven(property.Initializer.Value)) &&
        !property.GetLeadingTrivia().Any(static t => t.HasStructure || t.IsKind(SyntaxKind.SingleLineCommentTrivia) || t.IsKind(SyntaxKind.MultiLineCommentTrivia)) &&
        property.AccessorList.Accessors.All(static a => a is { Modifiers.Count: 0, AttributeLists.Count: 0, Body: null, ExpressionBody: null }) &&
        property.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration) &&
        property.AccessorList.Accessors[1].Kind() is SyntaxKind.SetAccessorDeclaration or SyntaxKind.InitAccessorDeclaration;
}
