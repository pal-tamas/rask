namespace Rask;

/// <summary>Rows that are all here.</summary>
internal sealed class HeldRows<TKey>(IReadOnlyList<PickRow> rows) : IOffered
{
    public IReadOnlyList<PickRow> Whole { get; } = rows;

    public Task<OfferedPage> Page(string typed, int skip, int take, IReadOnlyList<object?> held) => throw new NotSupportedException("The rows are all here.");

    public object Collect(Type declared, IReadOnlyList<object?> picked) => Answers.Of<TKey>(declared, picked);
}
