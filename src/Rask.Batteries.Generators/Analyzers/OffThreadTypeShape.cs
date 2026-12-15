using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     <c>[OffThread] record ReadWorkbook(byte[] Bytes) : IQuery&lt;Rows&gt;</c> — a message sent off the page's thread,
///     the form <c>[OffThread]</c> had before it went on a method.
/// </summary>
/// <remarks>
///     Reported beside the compiler's CS0592 (the attribute is valid on a method only), so the build names the static
///     method to write. Matched while the attribute binds to Rask's <c>OffThreadAttribute</c>, and by name once it binds to
///     nothing.
/// </remarks>
internal sealed class OffThreadTypeShape : IRetiredCqrsShape
{
    /// <summary>This shape's <see cref="IRetiredCqrsShape.Name" />.</summary>
    internal const string ShapeName = "OffThreadType";

    public string Name => ShapeName;

    public SyntaxKind Kind => SyntaxKind.Attribute;

    public (Location Location, string Message)? Match(SyntaxNodeAnalysisContext context)
    {
        var attribute = (AttributeSyntax)context.Node;
        if (RetiredSyntax.AttributeName(attribute) is not "OffThread" ||
            attribute.Parent?.Parent is not BaseTypeDeclarationSyntax type ||
            !IsRasks(context, attribute))
        {
            return null;
        }

        return (attribute.GetLocation(),
            $"[OffThread] on the type '{type.Identifier.ValueText}' is retired — put it on a static method that does the "
            + "work and returns a Task: [OffThread] static Task<Rows> Read(byte[] bytes)");
    }

    // Rask's own [OffThread], or one that binds to nothing; an attribute of the app's own of the same name is not it.
    private static bool IsRasks(SyntaxNodeAnalysisContext context, AttributeSyntax attribute) =>
        context.SemanticModel.GetTypeInfo(attribute, context.CancellationToken).Type is not { } bound ||
        bound.TypeKind == TypeKind.Error ||
        bound.ToDisplayString() is "Rask.OffThreadAttribute";
}
