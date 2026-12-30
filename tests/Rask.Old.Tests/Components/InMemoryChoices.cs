namespace Rask.OldTests.Components;

/// <summary>A read face's rows in memory — "Group 1", "Group 2", … — answered at once, as a SQLite read is.</summary>
/// <typeparam name="TKey">The rows' typed id.</typeparam>
internal sealed class InMemoryChoices<TKey>(string table, int count, Func<int, TKey> id) : IChoiceSource<TKey>
    where TKey : struct
{
    private ChoiceRow<TKey>[] All => [.. Enumerable.Range(1, count).Select(n => new ChoiceRow<TKey>(id(n), table + " " + n))];

    public Task<ChoiceRowPage<TKey>> Page(
        string typed, int skip, int take, IReadOnlyCollection<TKey>? picked = null, CancellationToken cancellationToken = default)
    {
        var found = All.Where(row => row.Text.Contains(typed, StringComparison.OrdinalIgnoreCase)).ToArray();
        ChoiceRow<TKey>[] held = [.. All.Where(row => (picked ?? []).Contains(row.Id))];
        return Task.FromResult(new ChoiceRowPage<TKey>([.. found.Skip(skip).Take(take)], found.Length, held));
    }

    public Task<ChoiceRow<TKey>?> Find(TKey key, CancellationToken cancellationToken = default) =>
        Task.FromResult(All.Where(row => EqualityComparer<TKey>.Default.Equals(row.Id, key)).Select(static row => (ChoiceRow<TKey>?)row).FirstOrDefault());
}
