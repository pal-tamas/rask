namespace Rask.Values;

/// <summary>
///     The base of a fixed set of values declared in code, each an <c>int</c> id and a code of its own — reference data
///     that lives only in the code, with no table, no seed and no foreign key:
///     <code>
///     public sealed partial record ParcelKind : Code
///     {
///         [Display(Name = "Letter")]  public static readonly ParcelKind Letter = new(1, "L");
///         [Display(Name = "Package")] public static readonly ParcelKind Package = new(2, "P");
///         [Retired, Display(Name = "Leaflet")] public static readonly ParcelKind Leaflet = new(3, "F");
///     }
///
///     public ParcelKind Kind { get; private set; }   // the kind_id column, an int
///     </code>
/// </summary>
/// <remarks>
///     <para>
///         A column holds the id, in the column a <c>BelongsTo</c> of the same name has — <c>kind_id</c> — with its
///         index. Everything else is <see cref="Code{TValue}" />'s.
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
