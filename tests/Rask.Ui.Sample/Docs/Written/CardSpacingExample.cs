namespace Parcels.Docs;

public sealed partial class CardSpacingExample : Component
{
    private string Spacing { get; set; } = "4";

    protected override Component? Render() =>
        Div.Class("mx-auto grid w-full max-w-sm gap-4")[
            Ui.ToggleGroup.Bind(() => Spacing).Outline.Sm.Class("justify-center")[
                Ui.ToggleGroupItem.Value("4")["16px"],
                Ui.ToggleGroupItem.Value("5")["20px"],
                Ui.ToggleGroupItem.Value("6")["24px"],
                Ui.ToggleGroupItem.Value("8")["32px"]
            ],
            Ui.Card.Class(Spacing switch
            {
                "5" => "[--card-spacing:--spacing(5)]",
                "6" => "[--card-spacing:--spacing(6)]",
                "8" => "[--card-spacing:--spacing(8)]",
                _ => "[--card-spacing:--spacing(4)]",
            })[
                Ui.CardHeader[
                    Ui.CardTitle["Login to your account"],
                    Ui.CardDescription["Enter your email below to login to your account"],
                    Ui.CardAction[Ui.Button.Link["Sign Up"]]
                ],
                Ui.CardContent[
                    Div.Class("flex flex-col gap-6")[
                        Div.Class("grid gap-2")[
                            Ui.Label.For("email-spacing")["Email"],
                            Ui.Input.Id("email-spacing").Type(InputType.Email).Placeholder("m@example.com").Required()
                        ],
                        Div.Class("grid gap-2")[
                            Div.Class("flex items-center")[
                                Ui.Label.For("password-spacing")["Password"],
                                A.Href("#").Class("ml-auto inline-block text-sm underline-offset-4 hover:underline")["Forgot your password?"]
                            ],
                            Ui.Input.Id("password-spacing").Type(InputType.Password).Required()
                        ]
                    ]
                ],
                Ui.CardFooter.Class("flex-col gap-2")[
                    Ui.Button.Class("w-full")["Login"],
                    Ui.Button.Outline.Class("w-full")["Login with Google"]
                ]
            ]
        ];
}
