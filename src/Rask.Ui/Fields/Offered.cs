using Rask.Core.Virtualization;

namespace Rask;

internal sealed record Offered<TKey>(IChoiceSource<TKey> Source) : IOffered
{
    public async Task<(IReadOnlyList<(object? Id, string Text, string? Detail)> Rows, int Total, (object? Id, string Text)? Held)> Page(string typed, int skip, int take, object? held)
    {
        var page = await Source.Page(typed, skip, take, held is TKey id ? [id] : null);
        return ([.. page.Rows.Select(static r => ((object?)r.Id, r.Text, r.Detail))], page.Total, page.Picked is [var first, ..] ? (first.Id, first.Text) : null);
    }
}
