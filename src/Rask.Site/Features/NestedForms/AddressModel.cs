namespace Rask.Site.Features;

// Plain data: the checkout that holds it says what an address must be (CheckoutModel.Rules).
public sealed class AddressModel
{
    public string Street { get; set; } = "";

    public string City { get; set; } = "";

    public string Country { get; set; } = "";
}
