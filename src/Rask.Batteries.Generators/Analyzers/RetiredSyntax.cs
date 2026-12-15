using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Rask.Batteries.Generators.Analyzers;

/// <summary>
///     What the retired Rask.Cqrs shapes share: the name a type or an attribute is written as, and whether it binds to
///     nothing — the one sign a shape needs once its type is deleted, and the one that leaves a type of the app's own of
///     the same name alone.
/// </summary>
internal static class RetiredSyntax
{
    /// <summary>What every retired request shape is replaced by.</summary>
    internal const string ReadsAndWrites =
        "a read is a Query(() => …) at the call site or a read face; a write is the aggregate's entry or Command(() => …); "
        + "an outside caller uses a minimal API";

    /// <summary>The simple name and type-argument count a type is written as — <c>IQuery&lt;T&gt;</c>, <c>Rask.Cqrs.ICommand</c>.</summary>
    internal static (string Name, int Arity)? Name(TypeSyntax type) => type switch
    {
        GenericNameSyntax generic => (generic.Identifier.ValueText, generic.TypeArgumentList.Arguments.Count),
        IdentifierNameSyntax identifier => (identifier.Identifier.ValueText, 0),
        QualifiedNameSyntax qualified => Name(qualified.Right),
        AliasQualifiedNameSyntax aliased => Name(aliased.Name),
        _ => null,
    };

    /// <summary>The name an attribute is written as, without the <c>Attribute</c> suffix: <c>[LocalOnly]</c> and <c>[LocalOnlyAttribute]</c> both read <c>LocalOnly</c>.</summary>
    internal static string? AttributeName(AttributeSyntax attribute)
    {
        if (Name(attribute.Name) is not { Arity: 0 } named)
        {
            return null;
        }

        const string Suffix = "Attribute";
        return named.Name.EndsWith(Suffix, StringComparison.Ordinal) && named.Name.Length > Suffix.Length
            ? named.Name.Substring(0, named.Name.Length - Suffix.Length)
            : named.Name;
    }

    /// <summary>Whether <paramref name="type" /> binds to nothing: an error type, or no type at all.</summary>
    internal static bool Unbound(SemanticModel model, TypeSyntax type, System.Threading.CancellationToken ct) =>
        model.GetTypeInfo(type, ct).Type is not { } bound || bound.TypeKind == TypeKind.Error;

    /// <summary>Whether <paramref name="attribute" /> binds to no attribute class.</summary>
    internal static bool Unbound(SemanticModel model, AttributeSyntax attribute, System.Threading.CancellationToken ct) =>
        model.GetTypeInfo(attribute, ct).Type is not { } bound || bound.TypeKind == TypeKind.Error;

    /// <summary>The type declaration a base list belongs to, by name, for the message: <c>'GetOrderHandler'</c>.</summary>
    internal static string Declaring(SyntaxNode node) =>
        node.FirstAncestorOrSelf<BaseTypeDeclarationSyntax>()?.Identifier.ValueText ?? "This type";
}
