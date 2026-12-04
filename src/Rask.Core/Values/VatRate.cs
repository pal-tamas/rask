namespace Rask.Values;

/// <summary>
///     A VAT rate in percent, 0 to 100, to two places: <c>VatRate.Create(27)</c>. What a <see cref="Pricing" /> is
///     reckoned at.
/// </summary>
/// <remarks>
///     An app keeps its own country's rates as constants —
///     <c>public static readonly VatRate Standard = VatRate.Create(27);</c> — and reads a foreign one from the file that
///     names it; Rask holds no table of rates.
/// </remarks>
/// <param name="Value">The rate in percent: <c>27</c> for 27%.</param>
public sealed partial record VatRate(decimal Value) : Number(Value, Min: 0, Max: 100, Scale: 2);
