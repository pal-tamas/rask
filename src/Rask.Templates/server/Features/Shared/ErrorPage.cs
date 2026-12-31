using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;

namespace Company.RaskServer.Features.Shared;

// [AllowAnonymous] because an error page that redirects to /login is worse than the error: if you
// later add a fallback authorization policy, this route must stay reachable.
[AllowAnonymous]
[Route("/error")]
public sealed partial class ErrorPage : Component
{
    protected override string? PageTitle => "Something went wrong";

    protected override Component? Render() =>
        Main.Class("mx-auto max-w-xl px-4 py-10")[
            Ui.Card[
                Ui.CardHeader[
                    H1.Class("text-2xl font-semibold tracking-tight")["Something went wrong"],
                    Ui.CardDescription["The request couldn't be completed. The error has been logged."]
                ],
                // The correlation id, and deliberately nothing else. Never render the exception,
                // its message, or a stack trace here — this page is served to whoever hit the
                // error, and the detail already went to ILogger where you can match it by this id.
                Activity.Current?.Id is { Length: > 0 } traceId
                    ? Ui.CardContent.Class("text-sm break-all text-muted-foreground")["Reference: ", Code[traceId]]
                    : null,
                Ui.CardFooter[Ui.Button.Href(Routes.HomePage())["Back to the app"]]
            ]
        ];
}
