using Rask.Site.Frame;

namespace Rask.Site.Kit;

/// <summary>The home page, framed as shadcn's own front page: the bar, a line of news, the headline, its cards drawn with the kit, and under them a whole app as its two files.</summary>
public sealed partial class FrontView : Component
{
    // Which of the two headlines stands there, until one is chosen.
    private static readonly (string Title, string Says)[] Headlines =
    [
        ("The whole app, in C#", "Pages, data, sign-in, jobs and deployment in one language. Drawn with components you can read, change and make your own."),
        ("Build the app, not the stack", "Rask is a web framework for C# with the parts a real app needs, and shadcn's components to draw it with."),
    ];

    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <summary>The headline: 0 or 1.</summary>
    public int? Headline { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (title, says) = Headlines[Headline ?? 0];
        return Div.Class("flex min-h-dvh flex-col bg-background text-foreground")[
            FrontBar.Address(Address),
            Main.Class("flex flex-1 flex-col")[
                Section.Class("mx-auto flex max-w-[1400px] flex-col items-center gap-2 px-6 py-8 text-center md:py-16 lg:py-20 lg:pb-12 xl:gap-4")[
                    Ui.Badge.Secondary.Class("bg-muted").Href(Address.Invoke(SiteAddress.Components))["shadcn/ui's components, in C#", Lucide.ArrowRight],
                    H1.Class("max-w-4xl font-sans! text-3xl leading-tight font-semibold tracking-tight text-balance text-primary lg:leading-[1.1] xl:text-5xl xl:tracking-tighter")[title],
                    P.Class("max-w-4xl text-base text-balance text-foreground sm:text-lg")[says],
                    Div.Class("flex w-full items-center justify-center gap-2 pt-2")[
                        Ui.Button.Href(Address.Invoke(SiteAddress.Guide("getting-started")))["Get Started"],
                        Ui.Button.Secondary.Href(Address.Invoke(SiteAddress.Components))["View Components"]]],
                KitCards,
                HomeCode.Address(Address)]];
    }
}
