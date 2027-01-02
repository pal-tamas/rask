using Rask.Core.Globalization;

namespace Rask.Values;

/// <summary>
///     A gross and a net that cannot be one price — <c>Pricing.FromBoth(gross, net, rate, quantity)</c> — refused as an
///     unprocessable value (422): a net above the gross or of the other sign, or a pair the VAT rate does not join
///     within one minor unit. A file's line holding it stops its load with this sentence.
/// </summary>
#pragma warning disable CA1710 // named for what it says, as Rask's refusals are (contributing/api-style.md)
#pragma warning disable RCS1194 // a refusal is built from its sentence, never from a bare message
public sealed class InvalidPricing : UnprocessableContent
#pragma warning restore RCS1194
#pragma warning restore CA1710
{
    internal InvalidPricing(Money gross, Money net, VatRate? rate)
    {
        Gross = gross;
        Net = net;
        Rate = rate;
    }

    /// <summary>The gross amount given.</summary>
    public Money Gross { get; }

    /// <summary>The net amount given.</summary>
    public Money Net { get; }

    /// <summary>The rate they were checked at; none when the net does not fit the gross at any rate.</summary>
    public VatRate? Rate { get; }

    /// <inheritdoc />
    public override string Sentence =>
        Rate is { } rate
            ? RaskStrings.Get(RaskString.MoneyPricingRate, "The net {0} and the gross {1} do not agree at {2}% VAT.", Net, Gross, rate.Value)
            : RaskStrings.Get(RaskString.MoneyPricingNet, "The net {0} does not fit the gross {1}.", Net, Gross);
}
