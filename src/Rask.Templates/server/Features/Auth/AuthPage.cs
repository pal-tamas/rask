namespace Company.RaskServer.Features.Auth;

// The card every sign-in page sits in. Yours to restyle: it is shadcn/ui's components (Rask.Ui) and plain Tailwind,
// compiled by this app's own Tailwind from Styles/app.css like every other page.
public abstract partial class AuthPage : Component
{
    // Named Content rather than Body: inside a markup host Body is the <body> element's chain entry.
    protected abstract Component? Content { get; }

    protected sealed override Component? Render() =>
        Main.Class("flex min-h-svh flex-col items-center justify-center bg-muted px-4 py-12")[
            Ui.Card.Class("w-full max-w-sm")[
                Ui.CardContent.Class("flex flex-col gap-6")[Content]
            ]
        ];

    protected static Component Title(string text) => H1.Class("text-xl font-semibold tracking-tight")[text];

    // A word on a line, on the card's ground.
    protected static Component Or(string text) => Ui.FieldSeparator.Class("*:data-[slot=field-separator-content]:bg-card")[text];

    // The rule of a field that must be filled, and what it says when it is not.
    protected static string[] Filled(string? value, string message) => string.IsNullOrWhiteSpace(value) ? [message] : [];

    protected static Component Error(string id, Component? message) =>
        Ui.Alert.Destructive.Id(id)[Lucide.CircleAlert, Ui.AlertTitle[message]];

    protected static Component Ok(string id, Component? message) =>
        Ui.Alert.Id(id)[Lucide.CircleCheck, Ui.AlertTitle[message]];
}
