namespace Rask.Data;

/// <summary>Which of SQL's aggregates a total of money is.</summary>
internal enum MoneyTotal
{
    /// <summary><c>SUM</c>.</summary>
    Sum,

    /// <summary><c>AVG</c>.</summary>
    Average,

    /// <summary><c>MIN</c>.</summary>
    Min,

    /// <summary><c>MAX</c>.</summary>
    Max,
}
