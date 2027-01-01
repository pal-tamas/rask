using System.Globalization;
using Rask.Core.Querying;

namespace UiTests;

/// <summary>A read face's rows in memory: those whose words hold what was typed, by id, each question kept: what was typed, the page, and the ids it was asked to name.</summary>
internal sealed class Companies(int count)
{
    public List<(string Typed, int Skip, int Take, string Picked)> Asked { get; } = [];

    /// <summary>The rows no list offers and a chosen one is still named by.</summary>
    public HashSet<int> Archived { get; } = [];

    /// <summary>What a save names to leave the rows old.</summary>
    public Type? Table { get; init; }

    /// <summary>The answer waits for this one, when it is set.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public static string NameOf(int id) => "Company " + id.ToString("000", CultureInfo.InvariantCulture);

    /// <summary>A new source every render, as a page's <c>Company.Choices(c =&gt; c.Name)</c> is.</summary>
    public IChoiceSource<int> Source() => new Rows(this, null, null);

    /// <summary>The rows of the ids a page read: its question is the ids as they are when it is built.</summary>
    public IChoiceSource<int> Among(IEnumerable<int> ids) => new Rows(this, [.. ids], null);

    /// <summary>A source that asks something else in every render.</summary>
    public IChoiceSource<int> AsOf(object moment) => new Rows(this, null, moment);

    private sealed class Rows(Companies companies, int[]? among, object? moment) : IChoiceSource<int>, IReadsTables
    {
        public IReadOnlyList<Type> Tables => companies.Table is { } table ? [table] : [];

        public object? Question { get; } = moment ?? (among is null ? null : string.Join(',', among));

        public async Task<ChoiceRowPage<int>> Page(string typed, int skip, int take, IReadOnlyCollection<int>? picked = null, CancellationToken cancellationToken = default)
        {
            companies.Asked.Add((typed, skip, take, string.Join(',', picked ?? [])));
            if (companies.Gate is { } gate)
            {
                await gate.Task;
            }

            ChoiceRow<int>[] found = [.. Enumerable.Range(1, companies.Count).Where(id => among?.Contains(id) != false && !companies.Archived.Contains(id)).Select(Row)
                .Where(row => row.Text.Contains(typed, StringComparison.OrdinalIgnoreCase))];
            return new ChoiceRowPage<int>([.. found.Skip(skip).Take(take)], found.Length, [.. (picked ?? []).Where(id => id >= 1 && id <= companies.Count).Select(Row)]);
        }

        public Task<ChoiceRow<int>?> Find(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(id >= 1 && id <= companies.Count ? Row(id) : (ChoiceRow<int>?)null);

        private static ChoiceRow<int> Row(int id) => new(id, NameOf(id));
    }

    private int Count { get; } = count;
}
