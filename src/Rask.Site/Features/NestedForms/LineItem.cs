namespace Rask.Site.Features;

// Plain data: the cart that holds the rows says what a row must be (CartModel.Rules).
public sealed class LineItem
{
    // Stable per-instance key for keyed row diffing (not bound to any input).
    public Guid Id { get; init; } = Guid.NewGuid();

    public string Description { get; set; } = "";

    public int Quantity { get; set; } = 1;
}
