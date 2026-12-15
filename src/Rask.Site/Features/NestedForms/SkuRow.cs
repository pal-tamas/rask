namespace Rask.Site.Features;

// Plain data: the invoice that holds the rows says what a row must be (InvoiceModel.Rules).
public sealed class SkuRow
{
    // Stable per-instance key for keyed row diffing — survives the up/down reorder.
    public Guid Id { get; init; } = Guid.NewGuid();

    public string Code { get; set; } = "";

    public decimal Price { get; set; } = 0.01m;
}
