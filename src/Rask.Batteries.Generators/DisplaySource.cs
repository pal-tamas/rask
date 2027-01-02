using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Rask.Batteries.Generators;

/// <summary>
///     A member's <c>[Display]</c> as C#: what a generated form model, its rows and its given ids call a member, copied
///     from the aggregate's property so every surface names it the one way.
/// </summary>
internal static class DisplaySource
{
    private const string DisplayAttribute = "System.ComponentModel.DataAnnotations.DisplayAttribute";

    /// <summary>The <c>[Display]</c> on <paramref name="member" />, or null for none.</summary>
    public static AttributeData? DisplayOf(ISymbol? member) =>
        member?.GetAttributes().FirstOrDefault(static a => a.AttributeClass?.ToDisplayString() is DisplayAttribute);

    /// <summary>
    ///     The C# of the name <paramref name="member" />'s <c>[Display]</c> gives it — a literal, or the attribute's
    ///     <c>GetName()</c> at run time where it names a <c>ResourceType</c> (a string or null) — or null for no name.
    /// </summary>
    public static string? DisplayNameOf(ISymbol? member)
    {
        if (DisplayOf(member) is not { } display)
        {
            return null;
        }

        if (display.NamedArguments.Any(static n => n.Key is "ResourceType" && !n.Value.IsNull))
        {
            return "(" + Construction(display) + ").GetName()";
        }

        return display.NamedArguments.FirstOrDefault(static n => n.Key is "Name").Value is { Value: string { Length: > 0 } } name
            ? name.ToCSharpString()
            : null;
    }

    /// <summary>The attribute as C# that declares it again: <c>[global::…DisplayAttribute(Name = "Jármű")]</c>.</summary>
    public static string Written(AttributeData attribute) =>
        "[" + attribute.AttributeClass!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + "("
        + string.Join(", ", attribute.ConstructorArguments.Select(Argument)
            .Concat(attribute.NamedArguments.Select(static n => n.Key + " = " + Argument(n.Value))))
        + ")]";

    // The attribute as an object the server builds — named arguments become an initializer.
    private static string Construction(AttributeData attribute)
    {
        var named = attribute.NamedArguments.Select(static n => n.Key + " = " + Argument(n.Value)).ToList();
        return "new " + attribute.AttributeClass!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) +
               "(" + string.Join(", ", attribute.ConstructorArguments.Select(Argument)) + ")" +
               (named.Count == 0 ? "" : " { " + string.Join(", ", named) + " }");
    }

    // One argument as C#. TypedConstant.ToCSharpString renders an array as a bare `{ a, b }`, which is not an expression
    // and so not an attribute argument: an array is written as the array creation a params argument is shorthand for.
    private static string Argument(TypedConstant constant) =>
        constant.Kind == TypedConstantKind.Array && !constant.IsNull
            ? "new " + constant.Type!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) + " { " +
              string.Join(", ", constant.Values.Select(Argument)) + " }"
            : constant.ToCSharpString();
}
