using Rask.Values;

namespace Rask.Site.Features;

public sealed class CartModel : IRules
{
    public IList<LineItem> Items { get; set; } = [];

    // A row's problem is named by its path, Items[1].Quantity, and shown under that row's field.
    public async IAsyncEnumerable<Problem> Rules()
    {
        for (var i = 0; i < Items.Count; i++)
        {
            var item = Items[i];
            if (string.IsNullOrWhiteSpace(item.Description))
            {
                yield return Problem.At(() => Items[i].Description, "Description is required.");
            }
            else if (item.Description.Length > 80)
            {
                yield return Problem.At(() => Items[i].Description, "Description must be 80 characters or fewer.");
            }

            if (item.Quantity < 1)
            {
                yield return Problem.At(() => Items[i].Quantity, "Quantity must be at least 1.");
            }
        }
    }
}
