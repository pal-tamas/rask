using Company.RaskServer.Features.Shared;
using Microsoft.AspNetCore.Authorization;

namespace Company.RaskServer.Features.Auth;

public sealed class ForgotPasswordModel
{
    public string Email { get; set; } = "";
}

// The answer is the same whether or not the address has an account here. Anything else would let anybody walk
// a list of addresses through this form to learn who is registered.
[AllowAnonymous]
[Guest]
[Route("/forgot-password")]
public sealed partial class ForgotPasswordPage : AuthPage
{
    private readonly ForgotPasswordModel _model = new();
    private AuthError _error;
    private bool _sent;

    protected override string? PageTitle => "Reset your password";

    protected override Component? Content => _sent ? Sent : Ask;

    private static Component Sent =>
        [
            Title("Check your email"),
            Ok("forgot-sent", "If an account exists for that address, a link to choose a new password is on its way."),
            Ui.FieldDescription["The link works once, and expires. ", A.Href(Routes.LoginPage())["Back to sign in"], "."]
        ];

    private Component Ask =>
        [
            Div.Class("space-y-2")[
                Title("Reset your password"),
                Ui.FieldDescription["Tell us the address you signed up with and we will send you a link."]
            ],
            _error is AuthError.None ? null : Error("forgot-error", AuthMessages.For(_error)),
            Form.Model(_model).OnSubmit(Submit).ConfirmLeave(false)[
                Ui.FieldGroup[
                    Ui.Field.Bind(() => _model.Email)[
                        Ui.Input.Bind(() => _model.Email).Id("email").Type(InputType.Email).Autocomplete("username")
                            .Validate(value => Filled(value, "Enter your email address."))],
                    Ui.Button.Submit.Id("forgot-submit")["Send the link"]
                ]
            ],
            Ui.FieldDescription.Class("text-center")["Remembered it? ", A.Href(Routes.LoginPage())["Sign in"], "."]
        ];

    private async Task Submit(ForgotPasswordModel model)
    {
        var result = await User.SendPasswordReset(model.Email);
        _error = result.Error;
        _sent = result.Succeeded;
    }
}
