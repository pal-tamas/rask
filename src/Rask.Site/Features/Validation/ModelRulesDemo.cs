using Rask.Core.Forms;

namespace Rask.Site.Features;

// Nothing on the form names the rule: ShippingWindow's own Rules() is asked as a date is picked and on submit, and its
// message lands under Delivery, the member it names.
public sealed partial class ModelRulesDemo : Component
{
    private readonly ShippingWindow _model = new();
    private string? _submission;

    private static Component? SummaryAlert(IReadOnlyList<ValidationEntry> entries) =>
        entries.Count == 0
            ? null
            : Ui.Callout.Danger.Role("alert")[Ui.CalloutText[Ul.Class("mb-0 ps-3")[
                    entries.Select((e, i) => Li.Key(i)[
                        e.Field.Length == 0
                            ? e.Message
                            : [Strong[e.Field], ": ", e.Message]
                    ])
                ]]];

    protected override Component? Render() =>
    [
        Ui.Form.Model(_model)
            .OnSubmit(m => _submission = $"Shipped: {m.Pickup:yyyy-MM-dd} → {m.Delivery:yyyy-MM-dd}")[m => [
            Div.Class("flex flex-col gap-3")[
                Validation.Summary.Template(SummaryAlert),
                Div[
                    Ui.DatePicker.Bind(() => m.Pickup).Label("Pickup").Id("vmr-pickup")
                ],
                Div[
                    Ui.DatePicker.Bind(() => m.Delivery).Label("Delivery").Id("vmr-delivery")
                ],
                Div[
                    Ui.Button.Primary.Icon(Ui.IconName.PaperAirplane).Submit["Ship"]
                ]
            ]
        ]],
        _submission is null
            ? null
            : Ui.Callout.Success.Icon(Ui.IconName.CheckCircle).Class("mt-3").Role("status").Text(_submission)
    ];
}
