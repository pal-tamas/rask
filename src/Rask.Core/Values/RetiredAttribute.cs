namespace Rask.Values;

/// <summary>
///     Marks a value of a <see cref="Code" /> or <see cref="Code{TValue}" /> that is no longer used:
///     <c>[Retired] public static readonly ParcelKind Leaflet = new(3, "L");</c>
/// </summary>
/// <remarks>
///     A retired value is still read, shown by its name and in <c>Every</c>; it is left out of <c>All</c> and every
///     picker, and a save that writes it to a row that did not hold it already is refused — the row that holds it keeps
///     it, as a row keeps an archived one it names. A value no static of the code declares is refused the same way.
/// </remarks>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = false)]
public sealed class RetiredAttribute : Attribute;
