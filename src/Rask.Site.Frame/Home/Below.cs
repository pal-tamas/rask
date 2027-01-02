namespace Rask.Site.Frame;

/// <summary>What stands under it: the start, what else comes with it, the foot.</summary>
internal sealed partial class Below : Component
{
    private static readonly (Component Icon, string Name, string Says, string To)[] Rest =
    [
        (Lucide.User, "Sign-in", "Accounts, roles, password resets", "authentication"),
        (Lucide.Clock, "Jobs", "Work that runs later, or every night", "jobs"),
        (Lucide.Mail, "Mail", "Written as components too", "mail"),
        (Lucide.Paperclip, "Files", "Uploads, kept with your data", "file-storage"),
        (Lucide.Forward, "Events", "One save leads to the next", "outbox"),
        (Lucide.Languages, "Languages", "Texts and dates in the reader's own", "localization"),
        (Lucide.CircleCheck, "Tests", "The page and its database, in memory", "testing"),
        (Lucide.Cloud, "Deploy", "One command to a server of yours", "deployment"),
    ];

    private static readonly (string Line, string Says)[] Start =
    [
        ("curl -sSL https://rask.sh/rask.sh | sh", "Installs it"),
        ("rask new Todos", "Makes an app"),
        ("rask dev", "Runs it, and follows what you type"),
    ];

    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    protected override Component? Render() =>
    [
        Section.Class("start mx-auto max-w-[80rem] px-4 pt-18 lg:grid lg:grid-cols-[1fr_2fr] lg:gap-10 lg:px-6 lg:pt-28")[
            Heading("Start your own"),
            Ul.Class("mt-5 lg:mt-0")[
                Start.Select((s, at) => Li.Key(s.Line)[
                    at == 0 ? null : Ui.Separator,
                    Ui.Item.Sm.Class("px-0")[
                        Ui.ItemContent[Ui.ItemTitle.Class("font-mono")[Code.Class("bg-transparent! p-0! font-mono text-[0.8125rem] font-medium whitespace-nowrap text-foreground!").Id("cmd-" + at)[s.Line]], Ui.ItemDescription[s.Says]],
                        Ui.ItemActions[Ui.Button.Ghost.IconSm.Aria("label", "Copy " + s.Line).Data("rask-copy", "cmd-" + at)[Lucide.Copy.Class("in-data-copied:hidden"), Lucide.Check.Class("hidden in-data-copied:block")]]]])]],
        Section.Class("mx-auto max-w-[80rem] px-4 pt-18 lg:grid lg:grid-cols-[1fr_2fr] lg:gap-10 lg:px-6 lg:pt-28")[
            Heading("Also in the box"),
            Ui.ItemGroup.Class("mt-5 grid gap-2 sm:grid-cols-2 lg:mt-0")[
                Rest.Select(r => Ui.Item.Outline.Sm.Key(r.Name).Href(Address(SiteAddress.Guide(r.To)))[
                    Ui.ItemMedia.Icon[r.Icon],
                    Ui.ItemContent[Ui.ItemTitle[r.Name], Ui.ItemDescription[r.Says]],
                    Ui.ItemActions[Lucide.ChevronRight.Class("size-4 text-muted-foreground")]])]],
        Div.Class("mt-auto pt-18 lg:pt-28")[SiteFoot.Address(Address)]
    ];

    private static Component Heading(string text) => H2.Class("font-sans! text-2xl font-semibold tracking-[-0.025em] lg:text-3xl")[text];
}
