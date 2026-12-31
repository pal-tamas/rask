using System.Globalization;

namespace Rask.Site.Kit;

public sealed partial class DataTableCellExample : Component
{
    protected override Component? Render() =>
        DataTable.Of(Payments.All)[t => [
            t.Column(p => p.Amount).Cell(p => Div.Class("font-medium")[p.Amount.ToString("C", CultureInfo.GetCultureInfo("en-US"))])
        ]];
}
