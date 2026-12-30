using System.ComponentModel.DataAnnotations;

namespace Parcels.Docs;

public sealed partial class InputFormExample : Component
{
    private Contact Person { get; } = new();

    protected override Component? Render() =>
        Form.Model(Person).Class("w-full max-w-sm").OnSubmit(_ => { })[
            Ui.FieldGroup[
                Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => Person.Name).Placeholder("Evil Rabbit")],
                Ui.Field[
                    Ui.FieldLabel["Email"],
                    Ui.Input.Bind(() => Person.Email).Type(InputType.Email).Placeholder("john@example.com"),
                    Ui.FieldDescription["We'll never share your email with anyone."]
                ],
                Div.Class("grid grid-cols-2 gap-4")[
                    Ui.Field[Ui.FieldLabel["Phone"], Ui.Input.Bind(() => Person.Phone).Type(InputType.Tel).Placeholder("+1 (555) 123-4567")],
                    Ui.Field[
                        Ui.FieldLabel["Country"],
                        Ui.Select.Bind(() => Person.Country)[
                            Ui.SelectTrigger[Ui.SelectValue],
                            Ui.SelectContent[
                                Ui.SelectGroup[
                                    Ui.SelectItem.Value("us")["United States"],
                                    Ui.SelectItem.Value("uk")["United Kingdom"],
                                    Ui.SelectItem.Value("ca")["Canada"]
                                ]
                            ]
                        ]
                    ]
                ],
                Ui.Field[Ui.FieldLabel["Address"], Ui.Input.Bind(() => Person.Address).Placeholder("123 Main St")],
                Ui.Field.Horizontal[Ui.Button.Outline["Cancel"], Ui.Button.Submit["Submit"]]
            ]
        ];

    private sealed class Contact
    {
        [Required]
        public string Name { get; set; } = "";

        public string? Email { get; set; }

        public string? Phone { get; set; }

        public string Country { get; set; } = "us";

        public string? Address { get; set; }
    }
}
