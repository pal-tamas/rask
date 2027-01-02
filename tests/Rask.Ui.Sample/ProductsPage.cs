namespace Parcels;

/// <summary>A picker of several over 500 products, searched and paged by their store.</summary>
[Route("/products")]
public sealed partial class ProductsPage : Component
{
    private sealed class Picks
    {
        public List<int> Products { get; set; } = [];
    }

    private readonly Picks _picks = new();

    protected override Component? Render() => Main.Class("p-4")[
        Ui.Field.Id("products-at")[Ui.FieldLabel["Products"], Ui.Combobox.Bind(() => _picks.Products).Items(new Stored())],
        P.Id("picked")[string.Join(',', _picks.Products)]
    ];

    private sealed class Stored : IChoiceSource<int>
    {
        public object? Question => "products";

        public Task<ChoiceRowPage<int>> Page(string typed, int skip, int take, IReadOnlyCollection<int>? picked = null, CancellationToken cancellationToken = default)
        {
            var found = Enumerable.Range(1, 500).Where(id => NameOf(id).Contains(typed, StringComparison.OrdinalIgnoreCase)).Select(Row).ToList();
            return Task.FromResult(new ChoiceRowPage<int>([.. found.Skip(skip).Take(take)], found.Count, [.. (picked ?? []).Select(Row)]));
        }

        public Task<ChoiceRow<int>?> Find(int id, CancellationToken cancellationToken = default) => Task.FromResult<ChoiceRow<int>?>(Row(id));

        private static string NameOf(int id) => $"Product {id:000}";

        private static ChoiceRow<int> Row(int id) => new(id, NameOf(id));
    }
}
