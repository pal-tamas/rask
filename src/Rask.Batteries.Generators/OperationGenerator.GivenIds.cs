using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Rask.Batteries.Generators;

// The ids of other aggregates an operation is handed — `VehicleId vehicle`, `IReadOnlyList<ProductId> products`, the
// `TankId` of each row of a list — which its entry asks are there before the step runs (`Rask.Data.GivenIds`): one query
// per aggregate they name, a failure under the parameter for each that is not. A typed id is told by its shape alone; the
// runtime asks only one some aggregate of the model is keyed by, so a child's own id costs nothing.
public sealed partial class OperationGenerator
{
    private const string GivenIdsFqn = "global::Rask.Data.GivenIds";

    // `.One("Vehicle", vehicle)`, `.Many("Products", products)`, `.Rows("Parts", parts, static (ids, row, at) => ids…)`:
    // what the parameter adds to the entry's GivenIds, or null for one that holds no typed id. One named by a [Display] —
    // its own, or the aggregate property's it writes — says that name when it misses: `.Named("Vehicle", "Jármű")`.
    private static string? GivenOf(EntryValue value, INamedTypeSymbol aggregate)
    {
        var field = Capitalised(value.Name);
        var name = Identifier(value.Name);
        var type = value.Type;
        var said = ValidationAttributeSource.DisplayNameOf(value.Annotated) ?? ValidationAttributeSource.DisplayNameOf(PropertyNamed(aggregate, field));
        var named = said is null ? "" : ".Named(" + Literal(field) + ", " + said + ")";

        if (IsTypedId(type))
        {
            return ".One(" + Literal(field) + ", " + name + ")" + named;
        }

        if (ListElementOf(type) is not { } element)
        {
            return null;
        }

        if (IsTypedId(element))
        {
            return ".Many(" + Literal(field) + ", " + name + ")" + named;
        }

        var held = RowIdsOf(element, ChildrenOf(aggregate, field));
        return held.Count == 0
            ? null
            : ".Rows(" + Literal(field) + ", " + name + ", static (ids, row, at) => ids" + string.Concat(held) + ")";
    }

    // The typed ids one row of a list holds, a call each: `.One(at + "Tank", row.Tank)`, each named by the row member's
    // [Display], else by that of the child's member of its name.
    private static List<string> RowIdsOf(ITypeSymbol row, INamedTypeSymbol? child)
    {
        var held = new List<string>();
        if (row is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct } named || named.SpecialType != SpecialType.None)
        {
            return held;
        }

        foreach (var property in named.GetMembers().OfType<IPropertySymbol>()
                     .Where(static p => p is { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public, GetMethod: not null }))
        {
            var member = "row." + Identifier(property.Name);
            var said = ValidationAttributeSource.DisplayNameOf(property)
                       ?? (child is null ? null : ValidationAttributeSource.DisplayNameOf(PropertyNamed(child, property.Name)));
            var naming = said is null ? "" : ".Named(at + " + Literal(property.Name) + ", " + said + ")";
            if (IsTypedId(property.Type))
            {
                held.Add(".One(at + " + Literal(property.Name) + ", " + member + ")" + naming);
            }
            else if (ListElementOf(property.Type) is { } element && IsTypedId(element))
            {
                held.Add(".Many(at + " + Literal(property.Name) + ", " + member + ")" + naming);
            }
        }

        return held;
    }

    // A typed id, nullable or not: a record struct named …Id holding one Value (docs/domain.md#strongly-typed-ids).
    private static bool IsTypedId(ITypeSymbol type)
    {
        var bare = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;

        return bare is INamedTypeSymbol { TypeKind: TypeKind.Struct, IsRecord: true, IsGenericType: false } named &&
               named.Name.Length > 2 &&
               named.Name.EndsWith("Id", StringComparison.Ordinal) &&
               named.GetMembers("Value").OfType<IPropertySymbol>().Any(static p => !p.IsStatic);
    }

    // What a list of something holds: an array's element, or the T of the IEnumerable<T> it is or implements. Text is no list.
    private static ITypeSymbol? ListElementOf(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol array)
        {
            return array.ElementType;
        }

        if (type.SpecialType == SpecialType.System_String || type is not INamedTypeSymbol named)
        {
            return null;
        }

        return new[] { named }.Concat(named.AllInterfaces)
            .FirstOrDefault(static i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            ?.TypeArguments[0];
    }

    // `new global::Rask.Data.GivenIds().One(…)…` for an operation handed typed ids; null for one handed none.
    private static string? GivenIdsOf(Operation operation)
    {
        var calls = operation.Parameters.Select(static p => p.Given).Where(static g => g is not null).ToList();
        return calls.Count == 0 ? null : "new " + GivenIdsFqn + "()" + string.Concat(calls);
    }

    // `, new …GivenIds()…` — or `, null` for an operation handed none — before the token.
    private static string GivenArgument(Operation operation) => ", " + (GivenIdsOf(operation) ?? "null");

    private static string Literal(string text) => SymbolDisplay.FormatLiteral(text, quote: true);
}
