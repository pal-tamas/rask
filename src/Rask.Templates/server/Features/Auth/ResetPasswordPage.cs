using Company.RaskServer.Features.Shared;
using Microsoft.AspNetCore.Authorization;

namespace Company.RaskServer.Features.Auth;

public sealed class ResetPasswordModel
{
    public string Password { get; set; } = "";

    public string Confirm { get; set; } = "";
}

// Reached from an emailed link carrying userId and token. No session is issued on success: a reset link gets
// forwarded, and reading the email must not be enough to be signed in. Every session the account had ends.
[AllowAnonymous]
[Guest]
[Route("/reset-password")]
public sealed partial class ResetPasswordPage : AuthPage
{
    private readonly ResetPasswordModel _model = new();
    private AuthError _error;
    private string? _mismatch;
    private bool _done;

    [QueryParam]
    public string? UserId { get; set; }

    [QueryParam]
    public string? Token { get; set; }

    protected override string? PageTitle => "Choose a new password";

    protected override Component? Content =>
        _done ? Done
        : string.IsNullOrEmpty(UserId) || string.IsNullOrEmpty(Token) ? Incomplete
        : Ask;

    private static Component Done =>
        [
            Title("Password changed"),
            Ok("reset-done", "Your password has been changed, and every session for this account is signed out."),
            Ui.FieldDescription[A.Href(Routes.LoginPage())["Sign in"], "."]
        ];

    private static Component Incomplete =>
        [
            Title("That link is incomplete"),
            Error("reset-error", "Open the link from your email in full, or ask for a new one."),
            Ui.FieldDescription[A.Href(Routes.ForgotPasswordPage())["Send another link"], "."]
        ];

    private Component Ask =>
        [
            Title("Choose a new password"),
            Message is null ? null : Error("reset-error", Message),
            Form.Model(_model).OnSubmit(Submit)[
                Ui.FieldGroup[
                    Ui.Field.Bind(() => _model.Password)[
                        Ui.FieldLabel["New password"],
                        Ui.Input.Id("password").Type(InputType.Password).Autocomplete("new-password")],
                    Ui.Field.Bind(() => _model.Confirm)[
                        Ui.FieldLabel["New password again"],
                        Ui.Input.Id("confirm").Type(InputType.Password).Autocomplete("new-password")],
                    Ui.Button.Submit.Id("reset-submit")["Change my password"]
                ]
            ]
        ];

    private string? Message => _mismatch ?? (_error is AuthError.None ? null : AuthMessages.For(_error));

    private async Task Submit(ResetPasswordModel model)
    {
        _mismatch = null;
        _error = AuthError.None;

        if (!string.Equals(model.Password, model.Confirm, StringComparison.Ordinal))
        {
            _mismatch = "Those two passwords do not match.";
            return;
        }

        var result = await User.ResetPassword(UserId!, Token!, model.Password);
        _error = result.Error;
        _done = result.Succeeded;
    }
}
