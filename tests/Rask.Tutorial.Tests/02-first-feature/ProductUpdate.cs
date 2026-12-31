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
            Ui.DialogHeader[Ui.DialogTitle["Edit product"]],
            Form.Model(Model).OnSubmit(r => Product.Update(Id, r))[r => [
                Ui.FieldGroup[
                    Ui.Field.Bind(() => r.Name),
                    Ui.Field.Bind(() => r.Price)[Ui.FieldDescription["What a customer pays, before tax."]],
                    Ui.Field.Bind(() => r.Stock)[Ui.FieldLabel["In stock"]],
                    Ui.Button.Submit["Save"]
                ]
            ]],
            Form.Model(Photo).OnSubmit(r => Product.Picture(Id, r))[r => [
                Ui.FieldGroup[
                    Ui.Field.Bind(() => r.Photo),
                    Ui.Button.Submit.Outline["Upload"]
                ]
            ]],
            Ui.DialogFooter[
                Ui.Button.Outline.OnClick(() => Product.Discontinue(Id))["Discontinue"],
                Ui.Button.Destructive.OnClick(Delete)["Delete"]
            ]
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
