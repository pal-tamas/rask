// The rask.sh hero's second file, compiled here (see Product.cs). An app's global usings bring these.
using Rask;
using Rask.Core;

namespace Rask.Testing.Database.Tests.Hero;

// A plain form: its field is the page's own, told UnitPrice's
// rule as it is typed. The submit calls the entry, and what
// Reprice refuses is said on the form.
public sealed partial class PriceForm : Component
{
    public ProductId Id { get; set; }

    UnitPrice? Price;

    protected override Component? Render() =>
        Ui.Form.OnSubmit(() => Product.Reprice(Id, Price!))[
            Ui.Field.Bind(() => Price).Label("Price"),
            Ui.Button.Primary.Submit["Save"]
        ];
}
