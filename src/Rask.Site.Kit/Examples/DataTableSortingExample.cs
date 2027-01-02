namespace Rask.Site.Kit;

public sealed partial class DataTableSortingExample : Component
{
    protected override Component? Render() =>
        DataTable.Of(Payments.All)[t => [
            t.Column(p => p.Status),
            t.Column(p => p.Email).Sortable()
        ]];
}
