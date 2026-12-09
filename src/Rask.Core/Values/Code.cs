namespace Rask.Values;

/// <summary>
///     The base of a fixed set of values declared in code, each an <c>int</c> id and a code of its own — reference data
///     that lives only in the code, with no table, no seed and no foreign key:
///     <code>
///     public sealed partial record Currency : Code
///     {
///         [Display(Name = "Forint")] public static readonly Currency Huf = new(1, "HUF");
///         [Display(Name = "Euró")]   public static readonly Currency Eur = new(2, "EUR");
///         [Retired, Display(Name = "Fehérorosz rubel")] public static readonly Currency Byr = new(3, "BYR");
///     }
///
///     public Currency Currency { get; private set; }   // the CurrencyId column, an int
///     </code>
/// </summary>
/// <remarks>
///     <para>
///         A column holds the id, in the column a <c>BelongsTo</c> of the same name has — <c>CurrencyId</c> — with its
///         index, so a reference to a table of these rows becomes one with no column changed: the migration drops the
///         foreign key, and the table once nothing else needs it. Everything else is <see cref="Code{TValue}" />'s.
///     </para>
/// </remarks>
public abstract record Code : Code<int>
{
    /// <summary>Holds <paramref name="id" />, written as <paramref name="code" />.</summary>
    /// <param name="id">The id a column stores and a wire carries.</param>
    /// <param name="code">What it is written as: <c>"HUF"</c>.</param>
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
