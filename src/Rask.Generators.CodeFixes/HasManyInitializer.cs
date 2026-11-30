using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Generators.CodeFixes;

// The one way an aggregate's children start: `= []`, the empty collection expression, as the RASK193 and RASK201 fixes
// write it after `{ get; }`.
internal static class HasManyInitializer
{
    public static EqualsValueClauseSyntax Empty =>
        SyntaxFactory.EqualsValueClause(
            SyntaxFactory.Token(SyntaxKind.EqualsToken).WithTrailingTrivia(SyntaxFactory.Space),
            SyntaxFactory.CollectionExpression());
}
