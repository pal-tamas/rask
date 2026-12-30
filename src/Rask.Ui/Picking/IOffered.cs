namespace Rask;

/// <summary>The rows a list offers, whatever the member they end in.</summary>
internal interface IOffered
{
    /// <summary>Every row, for a list that is held whole; null for one that is asked for its pages.</summary>
    IReadOnlyList<PickRow>? Whole => null;

    /// <summary>What it asks, as a value: equal for two that answer alike (<see cref="IChoiceSource{TKey}.Question" />).</summary>
    object? Question => null;

    /// <summary>A page of what is typed, with how many there are in all and the rows of <paramref name="held" />.</summary>
    Task<OfferedPage> Page(string typed, int skip, int take, IReadOnlyList<object?> held);

    /// <summary>Several answers as the member of type <paramref name="declared" /> holds them.</summary>
    object Collect(Type declared, IReadOnlyList<object?> picked);
}
