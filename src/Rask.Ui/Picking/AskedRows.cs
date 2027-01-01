using Rask.Core.Querying;

namespace Rask;

/// <summary>Rows searched and paged where they are kept: a read face's <c>Choices</c>, or a source of the app's own.</summary>
internal sealed class AskedRows<TKey>(IChoiceSource<TKey> source, Func<ChoiceRow<TKey>, IEnumerable<Component?>>? draw) : IOffered
{
    // Read as the source is handed over: a source says what it asks as it is built.
    public object? Question { get; } = source.Question;

    public IReadOnlyList<Type> Tables => (source as IReadsTables)?.Tables ?? [];

    public async Task<OfferedPage> Page(string typed, int skip, int take, IReadOnlyList<object?> held)
    {
        TKey[] ids = [.. held.OfType<TKey>()];
        var page = await source.Page(typed, skip, take, ids.Length == 0 ? null : ids).ConfigureAwait(false);
        return new OfferedPage([.. page.Rows.Select(Row)], page.Total, [.. page.Picked.Select(Row)]);
    }

    public object Collect(Type declared, IReadOnlyList<object?> picked) => Answers.Of<TKey>(declared, picked);

    private PickRow Row(ChoiceRow<TKey> row) => new(row.Id, row.Text, row.Detail, Draw: draw is null ? null : () => draw(row));
}
