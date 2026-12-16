namespace Rask.Values;

/// <summary>
///     The base of a fixed set of values declared in code, each an <c>int</c> id and a code of its own — reference data
///     that lives only in the code, with no table, no seed and no foreign key:
///     <code>
///     public sealed partial record FuelType : Code
///     {
///         [Display(Name = "Gázolaj")] public static readonly FuelType Diesel = new(1, "D");
///         [Display(Name = "AdBlue")]   public static readonly FuelType AdBlue = new(2, "AB");
///         [Retired, Display(Name = "Ólmozott benzin")] public static readonly FuelType Leaded = new(3, "L");
///     }
///
///     public FuelType FuelType { get; private set; }   // the fuel_type_id column, an int
///     </code>
/// </summary>
/// <remarks>
///     <para>
///         A column holds the id, in the column a <c>References</c> of the same name has — <c>fuel_type_id</c> — with its
///         index, so a reference to a table of these rows becomes one with no column changed: the migration drops the
///         foreign key, and the table once nothing else needs it. Everything else is <see cref="Code{TValue}" />'s.
///     </para>
/// </remarks>
public abstract record Code : Code<int>
{
    /// <summary>Holds <paramref name="id" />, written as <paramref name="code" />.</summary>
    /// <param name="id">The id a column stores and a wire carries.</param>
    /// <param name="code">What it is written as: <c>"D"</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="code" /> is empty or only blanks.</exception>
    protected Code(int id, string code)
        : base(id, Given(code))
    {
    }

    private static string Given(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return code;
    }
}
