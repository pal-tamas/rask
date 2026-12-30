namespace Rask.Site.Kit;

public sealed partial class DataTableSelectionExample : Component
{
    private readonly HashSet<string> _chosen = [];

    protected override Component? Render() =>
        DataTable.Of(Payments.All)[t => [
            t.Select(_chosen, p => p.Id),
            t.Column(p => p.Email)
        ]];
}
