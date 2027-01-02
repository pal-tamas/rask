namespace Rask.Generators.Shared;

/// <summary>
///     One member of a read face: a column, or a value object kept as itself, named for C# and mapped to the column or
///     columns the write model uses.
/// </summary>
/// <param name="Name">The member's name — <c>TotalAmount</c>.</param>
/// <param name="ColumnName">The column it maps to — <c>Total_Amount</c>, which the write model already owns.</param>
/// <param name="Path">
///     Where it lives on the write model — <c>Total.Amount</c> — so the runtime can find the property EF
///     actually built and copy what it decided.
/// </param>
/// <param name="TypeName">Its fully-qualified type, without a nullable annotation.</param>
/// <param name="Nullable">Whether it is declared nullable.</param>
/// <param name="IsReferenceType">
///     Whether the type is a class, so a non-nullable one needs an initializer the compiler accepts.
/// </param>
/// <param name="Shown">
///     The <c>[Display]</c>, <c>[DisplayFormat]</c> and <c>[ScaffoldColumn]</c> of the property it reads, written out, or
///     null: how a list names, writes and shows the column.
/// </param>
/// <param name="Shape">
///     The C# of its field shape — its value object's <c>__Field</c> and what the property's attributes add — or null
///     for one whose type says all there is.
/// </param>
/// <param name="AsKey">
///     The same column taken as another entity's key — <c>ProductId Product</c>, shaped by its attributes alone — for a
///     one-value type that may be one, or null. Which one the face takes is settled once every entity is known
///     (<see cref="ReadModelShape.KeepKeysTyped" />): a key is a reference candidate; any other one-value type is a value
///     object.
/// </param>
/// <param name="Whole">
///     Whether it is a value object of several values kept as itself — <c>Money Price</c> — which the read context maps as
///     the complex property the write model maps it to, rather than one column.
/// </param>
internal sealed record ReadMember(
    string Name,
    string ColumnName,
    string Path,
    string TypeName,
    bool Nullable,
    bool IsReferenceType,
    string? Shown = null,
    string? Shape = null,
    ReadMember? AsKey = null,
    bool Whole = false);
