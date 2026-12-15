using System.Text.RegularExpressions;
using Rask.Values;

namespace Rask.Site.Features;

public sealed partial class InvoiceModel : IRules
{
    public IList<SkuRow> Skus { get; set; } = [];

    // A row's problem is named by its path, Skus[1].Price, and shown under that row's field.
    public async IAsyncEnumerable<Problem> Rules()
    {
        for (var i = 0; i < Skus.Count; i++)
        {
            var sku = Skus[i];
            if (string.IsNullOrWhiteSpace(sku.Code))
            {
                yield return Problem.At(() => Skus[i].Code, "SKU is required.");
            }
            else if (!SkuCode().IsMatch(sku.Code))
            {
                yield return Problem.At(() => Skus[i].Code, "Use uppercase letters, digits, and dashes (3-12 chars).");
            }

            if (sku.Price is < 0.01m or > 99999.99m)
            {
                yield return Problem.At(() => Skus[i].Price, "Price must be greater than 0.");
            }
        }
    }

    [GeneratedRegex("^[A-Z0-9-]{3,12}$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SkuCode();
}
