using System.ComponentModel.DataAnnotations;
using Rask.Shadcn;

namespace Parcels.Docs;

public sealed partial class CardDemoExample : Component
{
    private readonly Login _login = new();

    protected override Component? Render() =>
        Ui.Card.Class("w-full max-w-sm")[
            Ui.CardHeader[
                Ui.CardTitle["Login to your account"],
                Ui.CardDescription["Enter your email below to login to your account"],
                Ui.CardAction[Ui.Button.Variant(Ui.ButtonVariant.Link)["Sign Up"]]
            ],
            Ui.CardContent[
                Form.Model(_login).Id("login").OnSubmit(_ => Task.CompletedTask)[login => [
                    Div.Class("flex flex-col gap-6")[
                        Div.Class("grid gap-2")[
                            Ui.Label.For("email")["Email"],
                            Ui.Input.Bind(() => login.Email).Id("email").Type(InputType.Email).Placeholder("m@example.com")
                        ],
                        Div.Class("grid gap-2")[
                            Div.Class("flex items-center")[
                                Ui.Label.For("password")["Password"],
                                A.Href("#").Class("ml-auto inline-block text-sm underline-offset-4 hover:underline")["Forgot your password?"]
                            ],
                            Ui.Input.Bind(() => login.Password).Id("password").Type(InputType.Password)
                        ]
                    ]
                ]]
            ],
            Ui.CardFooter.Class("flex-col gap-2")[
                Ui.Button.Submit.Class("w-full").Attributes(("form", "login"))["Login"],
                Ui.Button.Outline.Class("w-full")["Login with Google"]
            ]
        ];

    private sealed class Login
    {
        [Required] public string Email { get; set; } = "";

        [Required] public string Password { get; set; } = "";
    }
}
