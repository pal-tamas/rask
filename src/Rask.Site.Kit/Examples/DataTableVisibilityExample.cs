namespace Rask.Site.Kit;

public sealed partial class DataTableVisibilityExample : Component
{
    protected override Component? Render() =>
        DataTable.Of(Payments.All).Toolbar(DataTableViewOptions)[t => [
            t.Column(p => p.Status),
            t.Column(p => p.Email),
            t.Column(p => p.Amount)
        ]];
}
