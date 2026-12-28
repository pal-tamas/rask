// The rask.sh hero's second file, compiled here (see Product.cs). An app's global usings bring these.
using Rask;
using Rask.Core;
using Rask.Core.Forms;

namespace Rask.Testing.Database.Tests.Hero;

// A form over the entry's request, filled from the product:
// UnitPrice and Reprice check it as the field is left, and
// the submit hands it to Product.Reprice.
public sealed partial class PriceForm : Component
{
    public ProductId Id { get; set; }

    private Query<Product.RepriceRequest> Model =>
        Query(() => Product.RepriceRequest.Of(Id));

    protected override Component? Render() =>
        Ui.Form.Model(Model).OnSubmit(r => Product.Reprice(Id, r))[r => [
            Ui.Field.Bind(() => r.Price).Label("Price"),
            Ui.Button.Primary.Submit["Save"],
        ]];
}
