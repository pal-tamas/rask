namespace Rask.Values;

/// <summary>
///     A value that carries its own rule: a name, a price, a period. One line declares it, and the form, the column and the
///     message under the field follow from it.
/// </summary>
/// <remarks>
///     <para>
///         <c>Create</c> checks the rules and refuses what breaks them, so a value that exists is right and no code after it checks
///         again. Trimming, the column's length, the input's <c>maxlength</c>, <c>min</c> and <c>step</c> need nothing more.
///     </para>
///     <para><b>What to derive from</b></para>
///     <list type="table">
///         <listheader><term>Base</term><description>Holds, and the rules it takes</description></listheader>
///         <item><term><see cref="Text" /></term><description>a text, never blank: <c>MaxLength</c>, <c>MinLength</c>, <c>Pattern</c>, <c>Upper</c>, <c>Lower</c>, <c>Required: false</c></description></item>
///         <item><term><see cref="Number" /></term><description>a decimal: <c>Min</c>, <c>Max</c>, <c>Scale</c>, <c>Precision</c>, <c>Round</c></description></item>
///         <item><term><see cref="Integer" /></term><description>a whole number: <c>Min</c>, <c>Max</c></description></item>
///         <item><term><see cref="Day" /></term><description>a date: <c>NotBefore</c>, <c>NotAfter</c>, <c>NotAfterToday</c></description></item>
///         <item><term><see cref="Moment" /></term><description>an instant in UTC: <c>NotBefore</c>, <c>NotAfter</c>, <c>NotAfterNow</c></description></item>
///         <item><term><see cref="Range" /></term><description>two ends, the second not before the first: <c>Strict</c>, <c>Min</c>, <c>Max</c></description></item>
///         <item><term><see cref="DateRange" /></term><description>a first and a last day, used as it is</description></item>
///         <item><term><see cref="Email" />, <see cref="Phone" />, <see cref="Url" />, <see cref="Password" />, <see cref="Multiline" /></term><description>a text that also picks the input's type and keyboard</description></item>
///         <item><term><see cref="Value" /></term><description>any members, with rules you write in <see cref="Rules" /></description></item>
///     </list>
///     <para>A base whose rules are arguments also takes a <c>Message</c>, said instead of Rask's own words.</para>
///     <para><b>Making one</b></para>
///     <list type="table">
///         <listheader><term>Call</term><description>When a rule is broken</description></listheader>
///         <item><term><c>UnitPrice.Create(5m)</c></term><description>throws; a form shows it under the field, an endpoint answers 422</description></item>
///         <item><term><c>UnitPrice.TryCreate(5m, out var price, out var problems)</c></term><description>answers <c>false</c> and says why</description></item>
///         <item><term><c>UnitPrice.CreateOptional(null)</c></term><description>nothing given is <c>null</c>; anything else as <c>Create</c></description></item>
///     </list>
///     <para><b>The common mistake</b></para>
///     <para>
///         Writing the rule once more beside the value: an <c>if</c> in the page, a <c>[MaxLength]</c> on the property, a check in the
///         aggregate. A property is the value object, <c>UnitPrice Price</c>, and only a <c>bool</c> or an <c>enum</c> stays what it is.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 200);
/// public sealed partial record Vin(string Value) : Text(Value, MinLength: 17, MaxLength: 17, Upper: true);
/// public sealed partial record UnitPrice(decimal Value) : Number(Value, Min: 0, Scale: 2);
/// public sealed partial record InvoiceDay(DateOnly Value) : Day(Value, NotAfterToday: true);
/// public sealed partial record KmRange(int Start, int End) : Range(Start, End, Strict: true);
///     ]]></code>
///     <code><![CDATA[
/// var price = UnitPrice.Create(9.90m);
/// var dearer = price.Value + 1;                       // what it holds is .Value
///     ]]></code>
///     <para>A rule over several members is a <see cref="Problem" /> under the one it is about:</para>
///     <code><![CDATA[
/// public sealed partial record Opening(DateOnly? Date, decimal? Quantity) : Value
/// {
///     protected override IEnumerable<Problem> Rules()
///     {
///         if (Date is null != Quantity is null)
///         {
///             yield return Problem.At(Quantity, "Give both, or neither.");
///         }
///     }
/// }
///     ]]></code>
/// </example>
/// <page address="value-objects" title="Value objects" group="Data" order="2" search="Value objects in C#: one-line records with rules" />
public abstract partial record Value
{
    /// <summary>Checks <see cref="Rules" />, unless the value is being loaded from the database.</summary>
    /// <exception cref="UnprocessableContent">A rule refuses the value.</exception>
    protected Value()
        : this(checkNow: true)
    {
    }

    // The bases that hold state of their own (Text's text, a range's ends) check once it is set: C# runs this
    // constructor before theirs, but after the derived record's positional properties are assigned.
    private protected Value(bool checkNow)
    {
        if (checkNow)
        {
            Check(null);
        }
    }

    /// <summary>What is wrong with the value, if anything: yield one <see cref="Problem" /> per broken rule.</summary>
    /// <returns>Each rule the value breaks; none when it may be kept.</returns>
    /// <remarks>
    ///     Asked from the constructor, after the record's positional properties are set — so they can be read
    ///     here — and never when the value is loaded from a row.
    /// </remarks>
    protected virtual IEnumerable<Problem> Rules() => [];

    // The base's own problems, then the record's Rules(): refused together, or recorded by the TryCreate in flight.
    private protected void Check(List<Problem>? problems)
    {
        if (RowLoading.IsOn)
        {
            return;
        }

#pragma warning disable S1699 // asking the derived record's rules as it is built is what a value object is
        foreach (var problem in Rules().Where(static p => p.Holds()))
#pragma warning restore S1699
        {
            (problems ??= []).Add(problem);
        }

        if (problems is { Count: > 0 })
        {
            ValueAttempt.Refuse(problems);
        }
    }
}
