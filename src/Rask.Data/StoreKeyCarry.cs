namespace Rask.Data;

/// <summary>Which rows a store-key rebuild carries over to the new key, and what a waiting one leaves behind.</summary>
/// <param name="Pending">The column that is null on a waiting row, or null when no row ever waits.</param>
/// <param name="History">Whether the processed rows are carried too; when not, only the waiting ones are.</param>
/// <param name="Released">The columns a waiting row is carried without (null): the claim an instance held on it.</param>
internal sealed record StoreKeyCarry(string? Pending, bool History, IReadOnlySet<string> Released)
{
    /// <summary>Every row, as it is.</summary>
    internal static StoreKeyCarry All { get; } = new(null, History: true, new HashSet<string>(StringComparer.Ordinal));
}
