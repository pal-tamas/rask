namespace Rask.Values;

/// <summary>
///     A price in one currency: its gross, its net, the VAT between them, and the price of one unit of each —
///     <c>Pricing.FromGross(new Money(1270m, Currency.HUF), vat, litres)</c>.
/// </summary>
/// <remarks>
///     <para>
///         Made only by its factories, which hold it to one rule: the net and the VAT add up to the gross EXACTLY. The
///         amount given is kept as it is; the one worked out is rounded half away from zero to the currency's ISO 4217
///         minor unit, and the VAT is what is left (<see cref="FromGross" />: the net is rounded, the VAT is gross − net;
///         <see cref="FromNet" />: the VAT is rounded, the gross is net + VAT). A unit price is the total over the
///         quantity, exactly; over a quantity of 0, it is 0.
///     </para>
///     <para>
///         Stored in six columns: <c>Supplier_Gross</c>, <c>Supplier_Net</c>, <c>Supplier_Vat</c>,
///         <c>Supplier_GrossUnit</c>, <c>Supplier_NetUnit</c> (amounts, <c>decimal(28, 9)</c>) and the one
///         <c>Supplier_Currency</c> (<c>char(3)</c>). A query reads each amount as its column —
///         <c>SumAsync(t =&gt; t.Supplier.Vat.Amount)</c> is a <c>SUM</c> over <c>Supplier_Vat</c>.
///     </para>
/// </remarks>
public sealed record Pricing
{
    // Built by EF Core from the columns, and by a form's model: each amount is set, then the currency.
    private Pricing()
    {
        Currency = null!;
        Gross = Net = Vat = GrossUnit = NetUnit = null!;
    }

    private Pricing(Money gross, Money net, decimal quantity)
    {
        Currency = gross.Currency;
        Gross = gross;
        Net = net;
        Vat = gross - net;
        GrossUnit = quantity == 0m ? Money.Zero(Currency) : gross / quantity;
        NetUnit = quantity == 0m ? Money.Zero(Currency) : net / quantity;
    }

    /// <summary>The one currency of every amount.</summary>
    public Currency Currency { get; private set; }

    /// <summary>The gross amount: what is paid.</summary>
    public Money Gross { get => InCurrency(field); private set; }

    /// <summary>The net amount: the gross without its VAT.</summary>
    public Money Net { get => InCurrency(field); private set; }

    /// <summary>The VAT: the gross less the net, exactly.</summary>
    public Money Vat { get => InCurrency(field); private set; }

    /// <summary>The gross price of one unit: the gross over the quantity, exactly; 0 over none.</summary>
    public Money GrossUnit { get => InCurrency(field); private set; }

    /// <summary>The net price of one unit: the net over the quantity, exactly; 0 over none.</summary>
    public Money NetUnit { get => InCurrency(field); private set; }

    /// <summary>
    ///     The price of <paramref name="gross" /> at <paramref name="rate" />: the net is the gross over 1 + rate, rounded to
    ///     the minor unit; the VAT is the gross less the net.
    /// </summary>
    /// <param name="gross">The gross amount, kept as it is.</param>
    /// <param name="rate">The VAT rate.</param>
    /// <param name="quantity">How many units it is the price of: litres, pieces; the unit prices are 0 for 0.</param>
    /// <returns>The price.</returns>
    public static Pricing FromGross(Money gross, VatRate rate, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(gross);
        ArgumentNullException.ThrowIfNull(rate);
        var net = new Money(gross.Amount / Multiplier(rate), gross.Currency).Rounded();
        return new Pricing(gross, net, quantity);
    }

    /// <summary>
    ///     The price of <paramref name="net" /> at <paramref name="rate" />: the VAT is the net times the rate, rounded to the
    ///     minor unit; the gross is the net and the VAT.
    /// </summary>
    /// <param name="net">The net amount, kept as it is.</param>
    /// <param name="rate">The VAT rate.</param>
    /// <param name="quantity">How many units it is the price of; the unit prices are 0 for 0.</param>
    /// <returns>The price.</returns>
    public static Pricing FromNet(Money net, VatRate rate, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(rate);
        var vat = new Money(net.Amount * rate.Value / 100m, net.Currency).Rounded();
        return new Pricing(net + vat, net, quantity);
    }

    /// <summary>
    ///     The price of a gross and a net both given — a file's line holding both — checked against
    ///     <paramref name="rate" />: the net times 1 + rate, rounded to the minor unit, is within one minor unit of the
    ///     gross. Both are kept as they are; the VAT is the gross less the net.
    /// </summary>
    /// <param name="gross">The gross amount.</param>
    /// <param name="net">The net amount, of the gross's currency.</param>
    /// <param name="rate">The VAT rate the line names.</param>
    /// <param name="quantity">How many units it is the price of; the unit prices are 0 for 0.</param>
    /// <returns>The price.</returns>
    /// <exception cref="CurrencyMismatch">The two are of two currencies.</exception>
    /// <exception cref="InvalidPricing">
    ///     The net is above the gross or of the other sign, or the rate does not join them within one minor unit.
    /// </exception>
    public static Pricing FromBoth(Money gross, Money net, VatRate rate, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(gross);
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(rate);
        if (!gross.Currency.Equals(net.Currency))
        {
            throw new CurrencyMismatch(gross.Currency, net.Currency);
        }

        if (Math.Abs(net.Amount) > Math.Abs(gross.Amount) || (net.Amount != 0m && Math.Sign(net.Amount) != Math.Sign(gross.Amount)))
        {
            throw new InvalidPricing(gross, net, null);
        }

        var joined = new Money(net.Amount * Multiplier(rate), gross.Currency).Rounded();
        if (Math.Abs(joined.Amount - gross.Amount) > OneMinorUnit(gross.Currency))
        {
            throw new InvalidPricing(gross, net, rate);
        }

        return new Pricing(gross, net, quantity);
    }

    /// <summary>
    ///     A price again from the four amounts it was sent as — a page reading what the server answered, or a server reading a
    ///     price back: its currency is the gross's and its VAT is the gross less the net, as when it was made.
    /// </summary>
    /// <param name="gross">The gross amount.</param>
    /// <param name="net">The net amount.</param>
    /// <param name="grossUnit">The gross price of one unit.</param>
    /// <param name="netUnit">The net price of one unit.</param>
    /// <returns>The price.</returns>
    /// <exception cref="CurrencyMismatch">The four are not of one currency.</exception>
    public static Pricing Restore(Money gross, Money net, Money grossUnit, Money netUnit)
    {
        ArgumentNullException.ThrowIfNull(gross);
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(grossUnit);
        ArgumentNullException.ThrowIfNull(netUnit);
        foreach (var other in new[] { net, grossUnit, netUnit })
        {
            if (!gross.Currency.Equals(other.Currency))
            {
                throw new CurrencyMismatch(gross.Currency, other.Currency);
            }
        }

        return new Pricing
        {
            Currency = gross.Currency,
            Gross = gross,
            Net = net,
            Vat = gross - net,
            GrossUnit = grossUnit,
            NetUnit = netUnit,
        };
    }

    /// <summary>Two prices are one when their currency and every amount are.</summary>
    /// <param name="other">The other price.</param>
    /// <returns>Whether they are the same price.</returns>
    public bool Equals(Pricing? other) =>
        other is not null && Currency.Equals(other.Currency) &&
        Gross.Amount == other.Gross.Amount && Net.Amount == other.Net.Amount && Vat.Amount == other.Vat.Amount &&
        GrossUnit.Amount == other.GrossUnit.Amount && NetUnit.Amount == other.NetUnit.Amount;

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Currency, Gross.Amount, Net.Amount, Vat.Amount);

    private static decimal Multiplier(VatRate rate) => 1m + (rate.Value / 100m);

    private static decimal OneMinorUnit(Currency currency)
    {
        var unit = 1m;
        for (var place = 0; place < currency.MinorUnit; place++)
        {
            unit /= 10m;
        }

        return unit;
    }

    // An amount as its column held it is of no currency until the price says which: the price's own.
    private Money InCurrency(Money held) =>
        held is null || Currency is null || held.Currency.Equals(Currency) ? held! : new Money(held.Amount, Currency);
}
