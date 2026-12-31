namespace Rask;

/// <summary>What the rows of some ids are called, one after another, read when the badge is drawn.</summary>
/// <typeparam name="TKey">What identifies a row.</typeparam>
internal sealed partial class FilterNames<TKey> : Component
{
    /// <summary>The field's own choices.</summary>
    public required IChoiceSource<TKey> Of { get; set; }

    /// <summary>The ids whose rows are called.</summary>
    public required IReadOnlyList<TKey> Ids { get; set; }

    private Query<string> Names => Query(async () => string.Join(", ", (await Task.WhenAll(Ids.Select(id => Of.Find(id)))).Select(static row => row?.Text)));

    /// <inheritdoc />
    protected override Component? Render() => Names.Data;
}
