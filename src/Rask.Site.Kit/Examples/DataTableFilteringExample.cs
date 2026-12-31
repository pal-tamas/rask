namespace Rask.Site.Kit;

public sealed partial class DataTableFilteringExample : Component
{
    private string Typed { get; set; } = "";

    protected override Component? Render() =>
        DataTable.Of(Payments.All.Where(p => p.Email.Contains(Typed, StringComparison.OrdinalIgnoreCase)))
            .Toolbar(Ui.Input.Bind(() => Typed).Live().Placeholder("Filter emails...").Class("max-w-sm"))[t => [
            t.Column(p => p.Status),
            t.Column(p => p.Email)
        ]];
}
