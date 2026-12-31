namespace Rask.Site.Kit;

public sealed partial class DataTablePageExample : Component
{
    protected override Component? Render() =>
        Div.Class("container mx-auto py-10")[
            DataTable.Of(Payments.All)[t => [
                t.Column(p => p.Status),
                t.Column(p => p.Email),
                t.Column(p => p.Amount)
            ]]
        ];
}
