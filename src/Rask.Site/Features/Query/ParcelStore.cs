namespace Rask.Site.Features;

// The data behind the query demo: a page of parcels, one parcel, a search, and shipping one. Each waits a moment, as a
// network call would, so the loading and pending states are there to see. The store is scoped, so every visitor ships
// their own parcels.
public sealed class ParcelStore
{
    private static readonly string[] Recipients = ["Ada", "Grace", "Linus", "Margaret", "Ken", "Barbara"];
    private static readonly string[] Contents = ["books", "a keyboard", "tea", "a lamp", "records", "a kite"];

    private readonly List<Parcel> _parcels = Enumerable.Range(1, 12)
        .Select(i => new Parcel(i, Recipients[(i - 1) % 6], Contents[(i * 5) % 6], Shipped: false))
        .ToList();

    public const int PageSize = 4;

    public int Pages => (_parcels.Count + PageSize - 1) / PageSize;

    public async Task<ParcelPage> PageAsync(int page, CancellationToken cancellationToken)
    {
        await Task.Delay(300, cancellationToken);
        return new ParcelPage(page, Pages, _parcels.Skip((page - 1) * PageSize).Take(PageSize).ToList());
    }

    public async Task<Parcel?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await Task.Delay(300, cancellationToken);
        return _parcels.Find(p => p.Id == id);
    }

    // Long enough to SEE the row's pending state: a browser test on a busy runner missed a 450 ms window.
    public async Task ShipAsync(int id)
    {
        await Task.Delay(1500);
        var index = _parcels.FindIndex(p => p.Id == id);
        if (index >= 0)
        {
            _parcels[index] = _parcels[index] with { Shipped = true };
        }
    }

    public async Task<IReadOnlyList<Parcel>> SearchAsync(string contents, CancellationToken cancellationToken)
    {
        await Task.Delay(300, cancellationToken);
        return _parcels.Where(p => p.Contents.Contains(contents, StringComparison.OrdinalIgnoreCase)).ToList();
    }
}
