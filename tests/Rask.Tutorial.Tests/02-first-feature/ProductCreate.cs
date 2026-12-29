/*
## The forms

`[Over<ProductsPage>]` draws the list under the page, so `/products/create` is the list with a dialog open. The form fills in
`Product.CreateRequest`, a member for each parameter of `Create`, and its submit is the call that saves it. A save the entry took
closes the dialog.
*/

namespace Shop.Features.Products;

[Route("/products/create"), Over<ProductsPage>]
public sealed partial class ProductCreate : Component
{
    private readonly Product.CreateRequest Model = new();

    protected override string? PageTitle => "New product";

    protected override Component? Render() =>
        Ui.Dialog[
            Ui.Heading["New product"],
            Ui.Form.Model(Model).OnSubmit(Save)[r => [
                Ui.Field.Bind(() => r.Name).Label("Name"),
                Ui.Field.Bind(() => r.Price).Label("Price").Description("What a customer pays, before tax."),
                Ui.Field.Bind(() => r.Stock).Label("In stock"),
                Ui.Button.Primary.Submit["Add"]
            ]]
        ];

    private static async Task Save(Product.CreateRequest request)
    {
        var product = await Product.Create(request);
        Toast.Success($"{product.Name.Value} saved.");
    }
}
