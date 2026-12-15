namespace Rask.Site.Features;

// Sub-object binding — sub-class instance owns its own validation state under a single
// the form's built-in validation, with nothing declared.
public sealed partial class NestedSubObjectDemo : Component
{
    private readonly CheckoutModel _model = new();
    private string? _submission;

    private static Component FieldError(IReadOnlyList<string> msgs) =>
        [.. msgs.Select((m, i) => Div.Key(i).Class("text-danger text-sm mt-1")[m])];

    protected override Component? Render() =>
    [
        Form.Model(_model).OnSubmit(m => _submission =
                $"Checked out as {m.Name} to {m.Address.Street}, {m.Address.City} ({m.Address.Country}).").Class("flex flex-col gap-3")[
            Div[
                Ui.Input.Bind(() => _model.Name).Label("Name").Id("nf-name").MaxLength(60).AriaRequired(() => true).ShowValidation(false),
                Validation.Message.Template(FieldError).For(() => _model.Name)
            ],
            Div[
                Ui.Input.Bind(() => _model.Email).Label("Email")
                    .Id("nf-email")
                    .Type(InputType.Email).AriaRequired(() => true).ShowValidation(false),
                Validation.Message.Template(FieldError).For(() => _model.Email)
            ],
            Fieldset.Class("border rounded p-3 mt-2")[
                Legend.Class("text-base font-semibold")["Shipping address"],
                Div.Class("flex flex-col gap-3")[
                    Div[
                        Ui.Input.Bind(() => _model.Address.Street).Label("Street")
                            .Id("nf-street").AriaRequired(() => true).ShowValidation(false),
                        Validation.Message.Template(FieldError).For(() => _model.Address.Street)
                    ],
                    Div[
                        Ui.Input.Bind(() => _model.Address.City).Label("City")
                            .Id("nf-city").AriaRequired(() => true).ShowValidation(false),
                        Validation.Message.Template(FieldError).For(() => _model.Address.City)
                    ],
                    Div[
                        Ui.Input.Bind(() => _model.Address.Country).Label("Country (ISO)")
                            .Id("nf-country")
                            .MaxLength(2).AriaRequired(() => true).ShowValidation(false),
                        Validation.Message.Template(FieldError).For(() => _model.Address.Country)
                    ]
                ]
            ],
            Div[
                Ui.Button.Primary.Icon(Ui.IconName.CheckCircle).Submit.Id("nf-submit")["Place order"]
            ]
        ],
        _submission is null
            ? null
            : Ui.Callout.Success.Icon(Ui.IconName.CheckCircle).Class("mt-3").Id("nf-result").Role("status").Text(_submission)
    ];
}
