namespace Rask.Data;

/// <summary>
///     The member that names a row to a reader — a plate, a number, a name: <c>[Title] public Plate Plate { get; private set; }</c>.
/// </summary>
/// <remarks>
///     What a sentence about one row calls it: the row an exclusive range's period overlaps ("Ütközik ezzel: ABC-123,
///     2026. 03. 01. – 2026. 03. 10."). With none, a <c>Name</c> member names the row; with neither, the type's display
///     name does. A child is named by its aggregate's.
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class TitleAttribute : Attribute;
