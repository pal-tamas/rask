namespace Company.RaskServer.Features.Home;

[Route("/")]
public sealed partial class HomePage : Component
{
    protected override Component? Render() =>
        // A column so the footer sits at the bottom of a short page rather than under the fold.
        Div.Class("flex min-h-svh flex-col")[
            Header.Class("border-b pt-[env(safe-area-inset-top)]")[
                Div.Class("mx-auto flex h-14 w-full max-w-5xl items-center justify-between px-4")[
                    Span.Class("font-semibold")["Company.RaskServer"],
                    // rask:ifnot data
                    Ui.Button.Ghost.Href("https://rask.sh/docs")["Docs"]
                    // rask:end
                    // rask:if data
                    Ui.Button.Sm.Href(Routes.LoginPage())["Sign in"]
                    // rask:end
                ]
            ],
            Main.Class("flex grow flex-col items-center gap-8 px-4 py-16")[
                Div.Class("space-y-2 text-center")[
                    H1.Class("text-4xl font-extrabold tracking-tight text-balance")["Hello, Rask! 👋"],
                    P.Class("text-xl text-muted-foreground")["Your app is running."]
                ],
                Ui.Card.Class("w-full max-w-md")[
                    Ui.CardHeader[Ui.CardTitle["What to do next"]],
                    Ui.CardContent[
                        Ul.Class("space-y-3 text-sm")[
                            Li[Chip("rask dev"), " — run with hot reload"],
                            Li["Edit ", Chip("HomePage.cs"), " — the page updates as you save"]
                        ]
                    ],
                    Ui.CardFooter.Class("justify-end")[
                        Ui.Button.Href("https://rask.sh/docs/guides/00-overview/")["Start the tutorial", Lucide.ArrowRight]
                    ]
                ]
            ],
            Footer.Class("border-t p-4 pb-[max(1rem,env(safe-area-inset-bottom))] text-center text-sm text-muted-foreground")["Built with Rask."]
        ];

    // A file name or a command, set apart from the sentence around it.
    private static Component Chip(string text) =>
        Code.Class("rounded bg-muted px-[0.3rem] py-[0.2rem] font-mono text-sm font-semibold")[text];
}
