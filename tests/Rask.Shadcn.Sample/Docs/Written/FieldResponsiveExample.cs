using System.ComponentModel.DataAnnotations;
using Rask.Shadcn;

namespace Parcels.Docs;

public sealed partial class FieldResponsiveExample : Component
{
    private readonly Profile _profile = new();

    protected override Component? Render() =>
        Div.Class("w-full max-w-4xl")[
            Form.Model(_profile).OnSubmit(_ => Task.CompletedTask)[profile => [
                Ui.FieldSet[
                    Ui.FieldLegend["Profile"],
                    Ui.FieldDescription["Fill in your profile information."],
                    Ui.FieldSeparator,
                    Ui.FieldGroup[
                        Ui.Field.Responsive[
                            Ui.FieldContent[Ui.FieldLabel["Name"], Ui.FieldDescription["Provide your full name for identification"]],
                            Ui.Input.Bind(() => profile.Name).Placeholder("Evil Rabbit")
                        ],
                        Ui.FieldSeparator,
                        Ui.Field.Responsive[
                            Ui.Button.Submit["Submit"],
                            Ui.Button.Outline["Cancel"]
                        ]
                    ]
                ]
            ]]
        ];

    private sealed class Profile
    {
        [Required] public string Name { get; set; } = "";
    }
}
