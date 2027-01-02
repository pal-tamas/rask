namespace Rask.Values;

/// <summary>Sums money: <c>prices.Sum(Currency.EUR)</c>.</summary>
public static class MoneyEnumerable
{
    extension(IEnumerable<Money> amounts)
    {
        /// <summary>
        ///     The sum of the amounts, every one of <paramref name="currency" />: <c>lines.Select(l =&gt; l.Price).Sum(Currency.EUR)</c>.
        ///     None is zero of it.
        /// </summary>
        /// <param name="currency">The currency every amount is of, and the sum's when there are none.</param>
        /// <returns>The sum.</returns>
        /// <exception cref="CurrencyMismatch">An amount is of another currency.</exception>
        public Money Sum(Currency currency)
        {
            ArgumentNullException.ThrowIfNull(amounts);
            var sum = Money.Zero(currency);
            foreach (var amount in amounts)
            {
                sum += amount;
            }

            return sum;
        }
    }
}
