using System.Globalization;

namespace Rask.Values;

/// <summary>
///     The base of a fixed set of values declared in code, stored as the value itself — reference data that lives only
///     in the code, with no table, no seed and no foreign key:
///     <code>
///     public sealed partial record CorrectionKind : Code&lt;string&gt;
///     {
///         [Display(Name = "Helyesbítés")]  public static readonly CorrectionKind Correction   = new("H");
///         [Display(Name = "Önellenőrzés")] public static readonly CorrectionKind SelfRevision = new("O");
///     }
///     </code>
/// </summary>
/// <remarks>
///     <para>
///         The values are the record's <c>static readonly</c> fields of its own type, in the order they are declared
///         (or as <c>[Display(Order = …)]</c> says). Rask writes the rest: <c>All</c> (every value not
///         <see cref="RetiredAttribute">[Retired]</see>), <c>Every</c> (the retired ones too), <c>Create</c>,
///         <c>TryCreate</c> and <c>Check</c>, which accept only a declared value, <c>Code</c>, <see cref="Name" /> from
///         <c>[Display(Name = …)]</c>, and equality by <see cref="Value" />.
///     </para>
///     <para>
///         A column holds <see cref="Value" />; JSON and the wire carry it bare. A value read that the code does not
///         declare is never a failed read: it is a value of the code that is not <see cref="IsKnown" />, shown as it was
///         stored and refused for a new write, as a retired one is. <see cref="Code" /> is the same over an <c>int</c>
///         id with a code of its own.
///     </para>
/// </remarks>
/// <typeparam name="TValue">What it is stored as: <c>string</c>, <c>int</c>, <c>long</c>, <c>short</c> or <c>byte</c>.</typeparam>
public abstract record Code<TValue> : ICode
    where TValue : notnull
{
    private readonly string _code;

    /// <summary>Holds <paramref name="value" />, written as itself.</summary>
    /// <param name="value">The value stored and carried.</param>
    protected Code(TValue value)
        : this(value, null)
    {
    }

    private protected Code(TValue value, string? code)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
        _code = code ?? Written(value);
    }

    /// <summary>The value a column stores and a wire carries.</summary>
    public TValue Value { get; }

    /// <summary>What a person is shown: its <c>[Display(Name = …)]</c>, else its code. Never read by a query: it lives in the code.</summary>
    public abstract string Name { get; }

    /// <summary>Whether it is declared <c>[Retired]</c>: still read and shown, never offered by a picker, never newly written.</summary>
    public abstract bool IsRetired { get; }

    /// <summary>Whether the code declares it; false for a stored value no static of the code is.</summary>
    public abstract bool IsKnown { get; }

    object ICode.Value => Value;

    string ICode.Code => _code;

    /// <summary>Its code: <c>"HUF"</c>, <c>"H"</c>.</summary>
    /// <returns>The code.</returns>
    public sealed override string ToString() => _code;

    /// <summary>A stored value written as text, culture-invariant: what a value no static declares is called.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Its text.</returns>
    internal static string Written(TValue value) =>
        value is IFormattable formattable ? formattable.ToString(null, CultureInfo.InvariantCulture) : value.ToString() ?? "";
}
