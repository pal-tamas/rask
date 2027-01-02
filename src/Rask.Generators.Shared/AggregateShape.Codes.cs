using Microsoft.CodeAnalysis;

namespace Rask.Generators.Shared;

// A fixed set of values declared in code — `record PackageType : Code`, `record CorrectionKind : Code<string>` — is one value
// a column holds, as an enum is: never a value object of columns, never an entity.
internal static partial class AggregateShape
{
    /// <summary>
    ///     The type a code is stored as — the <c>TValue</c> of the <c>Rask.Values.Code&lt;TValue&gt;</c> it derives from,
    ///     <c>int</c> for a <c>Rask.Values.Code</c> — or null for any other type, the bases themselves included.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The stored type, or null.</returns>
    public static ITypeSymbol? CodeStoredOf(ITypeSymbol? type)
    {
        if (type is not INamedTypeSymbol named || named.IsAbstract)
        {
            return null;
        }

        for (var current = named.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Code", Arity: 1, ContainingType: null } && IsRaskValuesType(current))
            {
                return current.TypeArguments[0];
            }
        }

        return null;
    }

    /// <summary>Whether <paramref name="type" /> is a code: <c>record PackageType : Code</c>, <c>record Kind : Code&lt;string&gt;</c>.</summary>
    /// <param name="type">The type.</param>
    /// <returns>True for a code.</returns>
    public static bool IsCode(ITypeSymbol? type) => CodeStoredOf(type) is not null;

    /// <summary>
    ///     Whether <paramref name="type" /> is one of Rask.Values' own fixed sets, a value named by its standard's code: a
    ///     <c>Country</c> (ISO 3166-1), a <c>Currency</c> (ISO 4217) or a <c>Culture</c> (BCP 47).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>True for one of the three.</returns>
    public static bool IsIsoCode(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "Country" or "Currency" or "Culture", Arity: 0, ContainingType: null } named && IsRaskValuesType(named);

    /// <summary>The Rask.Values base a code derives from directly — <c>Code</c> or <c>Code&lt;TValue&gt;</c> — or null.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The base, as it is written: <c>Code</c>, <c>Code&lt;string&gt;</c>.</returns>
    public static string? CodeBaseOf(INamedTypeSymbol type)
    {
        if (type.BaseType is not { Name: "Code", ContainingType: null } direct || !IsRaskValuesType(direct))
        {
            return null;
        }

        return direct.Arity == 0
            ? "Code"
            : "Code<" + direct.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + ">";
    }

    /// <summary>Whether a code's stored type is one a column, JSON and a form read: <c>string</c>, <c>int</c>, <c>long</c>, <c>short</c>, <c>byte</c>.</summary>
    /// <param name="stored">The stored type.</param>
    /// <returns>True for one of those.</returns>
    public static bool IsCodeStorable(ITypeSymbol stored) =>
        stored.SpecialType is SpecialType.System_String or SpecialType.System_Int32 or SpecialType.System_Int64
            or SpecialType.System_Int16 or SpecialType.System_Byte;

    /// <summary>Whether <paramref name="type" /> is a <c>Rask.Values.Code</c>: an <c>int</c> id with a code of its own.</summary>
    /// <param name="type">The type.</param>
    /// <returns>True for one.</returns>
    public static bool IsIdCode(ITypeSymbol? type)
    {
        for (var current = (type as INamedTypeSymbol)?.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Code", Arity: 0, ContainingType: null } && IsRaskValuesType(current))
            {
                return true;
            }
        }

        return false;
    }
}
