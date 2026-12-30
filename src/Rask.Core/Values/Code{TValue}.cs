using System.Globalization;

namespace Rask.Values;

/// <summary>
///     A fixed list that changes with a release and not with a user: package types, kinds of a correction. It is written in the code, with a
///     name for people and a value for the column.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term>Write</term><description>You get</description></listheader>
///         <item><term><c>Package.All</c></term><description>what may be chosen, in the order written</description></item>
///         <item><term><c>Package.Box.Name</c></term><description>the name for people, in the reader's language when the app has more</description></item>
///         <item><term><c>Package.Create(1)</c></term><description>the one with that value; an unknown one is refused under its field</description></item>
///         <item><term><c>Vehicle.Where(v => v.Package == Package.Box)</c></term><description>a comparison in the database</description></item>
///     </list>
///     <para>
///         <c>: Code</c> stores a whole number, <c>: Code&lt;string></c> a text. A select or a radio group bound to one offers <c>All</c>
///         by itself. A list without values of its own may stay an <c>enum</c>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Deleting a value that rows still hold. Mark it <c>[Retired]</c>: it is read and shown as before, and no longer offered.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using System.ComponentModel.DataAnnotations;
///
/// public sealed partial record Package : Code
/// {
///     [Display(Name = "Box")]
///     public static readonly Package Box = new(1, "D");
///
///     [Display(Name = "Electricity")]
///     public static readonly Package Electric = new(2, "E");
///
///     [Retired, Display(Name = "Old crate")]
///     public static readonly Package Crate = new(3, "L");
/// }
///
/// public sealed partial class Vehicle : Aggregate<VehicleId>
/// {
///     public Package Package { get; private set; } = Package.Box;
///
///     public static Task<Vehicle> Create(CreateRequest r) => Create<Vehicle>(r);
/// }
///     ]]></code>
/// </example>
/// <page address="codes" title="Fixed lists" group="Data" description="A fixed list that changes with a release and not with a user: written in code, with a name for people, a value for the column, and offered by every select." order="22" steps="none" search="Reference data in C#: typed lists with names" />
/// <typeparam name="TValue">What the column holds: an <see cref="int" /> or a <see cref="string" />.</typeparam>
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

    /// <summary>Its code: <c>"D"</c>, <c>"H"</c>.</summary>
    /// <returns>The code.</returns>
    public sealed override string ToString() => _code;

    /// <summary>A stored value written as text, culture-invariant: what a value no static declares is called.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Its text.</returns>
    internal static string Written(TValue value) =>
        value is IFormattable formattable ? formattable.ToString(null, CultureInfo.InvariantCulture) : value.ToString() ?? "";
}
