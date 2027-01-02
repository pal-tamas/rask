using Rask.Generators.Shared;

namespace Rask.Batteries.Generators;

/// <summary>How generated code writes one property of an entity it did not declare: directly, or through an accessor.</summary>
/// <param name="Kind">A public setter, a private one, or the compiler's backing field of a <c>{ get; }</c> property.</param>
/// <param name="AccessorName">The <c>[UnsafeAccessor]</c> method (or generic class) generated code calls.</param>
/// <param name="TargetType">The type that declares the property.</param>
/// <param name="ValueType">What the property holds.</param>
/// <param name="TypeParameters">The declaring type's type parameters, for a property a generic base declares.</param>
/// <param name="TypeArguments">What the entity closes them with.</param>
/// <param name="Constraints">The type parameters' constraints, restated on the accessor class.</param>
/// <param name="ByRef">Whether the target is a value type, reached by reference so the write does not land in a copy.</param>
internal sealed record Write(
    ModelWriteKind Kind,
    string AccessorName,
    string TargetType,
    string ValueType,
    string? TypeParameters,
    string? TypeArguments,
    string Constraints,
    bool ByRef);
