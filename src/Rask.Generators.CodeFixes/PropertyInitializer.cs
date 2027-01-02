using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

/// <summary>Takes a property's initializer off: <c>{ get; private set; } = null!;   // why</c> → <c>{ get; private set; }   // why</c>.</summary>
internal static class PropertyInitializer
{
    /// <summary>The property without its initializer and the semicolon that ends it, the comment after it kept.</summary>
    public static PropertyDeclarationSyntax Removed(PropertyDeclarationSyntax property)
    {
        var trailing = property.SemicolonToken.TrailingTrivia;
        var withoutInitializer = property.WithInitializer(null).WithSemicolonToken(default);
        var last = withoutInitializer.GetLastToken();
        return withoutInitializer.ReplaceToken(last, last.WithTrailingTrivia(trailing));
    }
}
