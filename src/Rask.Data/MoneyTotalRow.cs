namespace Rask.Data;

/// <summary>What a total of money reads in its one row: how many rows hold an amount, the aggregate, and the currencies.</summary>
/// <param name="Held">The rows whose amount is not null.</param>
/// <param name="Amount">The aggregate of the amounts.</param>
/// <param name="Low">The least currency, or null for money of one known currency.</param>
/// <param name="High">The greatest currency, or null for money of one known currency.</param>
internal sealed record MoneyTotalRow(int Held, decimal? Amount, Currency? Low, Currency? High);
