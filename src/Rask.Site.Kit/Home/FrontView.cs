using Rask.Site.Frame;

namespace Rask.Site.Kit;

/// <summary>The home page, framed as shadcn's own front page: a line of news, the headline, its cards drawn with the kit, and under them a whole app as its two files.</summary>
public sealed partial class FrontView : Component
{
    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class("flex min-h-dvh flex-col bg-background text-foreground")[
            SiteBar.Address(Address).Menu(false),
            Main.Class("flex flex-1 flex-col")[
                Section.Class("mx-auto flex max-w-[1400px] flex-col items-center gap-2 px-6 py-8 text-center md:py-16 lg:py-20 lg:pb-12 xl:gap-4")[
                    Ui.Badge.Secondary.Class("bg-muted").Href(Address.Invoke(SiteAddress.Components))["shadcn/ui's components, in C#", Lucide.ArrowRight],
                    H1.Class("max-w-4xl font-sans! text-3xl leading-tight font-semibold tracking-tight text-balance text-primary lg:leading-[1.1] xl:text-5xl xl:tracking-tighter")["The whole app, in C#"],
                    P.Class("max-w-4xl text-base text-balance text-foreground sm:text-lg")["Pages, data, sign-in, jobs and deployment in one language. Drawn with components you can read, change and make your own."],
                    Div.Class("flex w-full items-center justify-center gap-2 pt-2")[
                        Ui.Button.Href(Address.Invoke(SiteAddress.Guide("getting-started")))["Get Started"],
                        Ui.Button.Secondary.Href(Address.Invoke(SiteAddress.Components))["View Components"]]],
                KitCards,
                HomeCode.Address(Address)]];
}
