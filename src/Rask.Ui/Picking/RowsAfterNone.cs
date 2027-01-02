namespace Rask;

/// <summary>Rows asked for a page at a time, after the one that chooses nothing: it takes the first place of the first page.</summary>
internal sealed class RowsAfterNone(IOffered rows, PickRow none) : IOffered
{
    public object? Question => rows.Question;

    public IReadOnlyList<Type> Tables => rows.Tables;

    public async Task<OfferedPage> Page(string typed, int skip, int take, IReadOnlyList<object?> held)
    {
        var page = await rows.Page(typed, Math.Max(0, skip - 1), skip == 0 ? take - 1 : take, held).ConfigureAwait(false);
        return new OfferedPage(skip == 0 ? [none, .. page.Rows] : page.Rows, page.Total + 1, page.Held);
    }

    public object Collect(Type declared, IReadOnlyList<object?> picked) => rows.Collect(declared, picked);
}
