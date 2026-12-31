namespace Rask.Core.Forms;

/// <summary>What becomes of the zeros at the end of an amount in a field.</summary>
internal enum MoneyZeros
{
    /// <summary>They stand as the value holds them.</summary>
    AsHeld,

    /// <summary>They go: <c>10000.50</c> is 10 000,5.</summary>
    None,

    /// <summary>There are always as many decimals as the amount may have: <c>10000.5</c> is 10 000,50.</summary>
    Full,
}
