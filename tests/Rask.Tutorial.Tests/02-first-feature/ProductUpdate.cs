/*
The form of a stored product reads its request off the product. When somebody saved the product meanwhile, the reader is told
and nothing is overwritten.
*/

namespace Shop.Features.Products;

[Route("/products/{Id}/update"), Over<ProductsPage>]
public sealed partial class ProductUpdate : Component
{
    public ProductId Id { get; set; }

    // Read off the stored product, at its version.
    private Query<Product.UpdateRequest> Model => Query(() => Product.UpdateRequest.Of(Id));

    private readonly Product.PictureRequest Photo = new();

    protected override string? PageTitle => "Edit product";

    protected override Component? Render() =>
        Ui.Dialog[
            Ui.Form.Model(Model).OnSubmit(r => Product.Update(Id, r))[r => [
                Ui.Heading[$"Edit {r.Name}"],
                Ui.Field.Bind(() => r.Name).Label("Name"),
                Ui.Field.Bind(() => r.Price).Label("Price").Description("What a customer pays, before tax."),
                Ui.Field.Bind(() => r.Stock).Label("In stock"),
                Ui.Button.Primary.Submit["Save"]
            ]],
            Ui.Form.Model(Photo).OnSubmit(r => Product.Picture(Id, r))[r => [
                Ui.Field.Bind(() => r.Photo).Label("Photo"),
                Ui.Button.Submit["Upload"]
            ]],
            Ui.Button.OnClick(() => Product.Discontinue(Id))["Discontinue"],
            Ui.Button.Danger.OnClick(Delete)["Delete"]
        ];

    private async Task Delete()
    {
        await Product.Delete(Id);
        Routes.ProductsPage().Go();
    }
}

/*
No form states a rule. As a field is left, the entry is tried without saving, and what it refuses stands under the field, or at
the top of the form when the refusal names none. [Forms](https://rask.sh/docs/guides/forms/) has the rest.

## The migration

```bash
rask db add AddProduct
```

This writes a migration into `Migrations/`; commit it with the code. The app applies it when it starts. Do the same after every
change of an aggregate.
*/
