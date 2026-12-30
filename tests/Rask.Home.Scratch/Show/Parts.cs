namespace TodoApp;

/// <summary>The site's bar.</summary>
internal sealed partial class Bar : Component
{
    protected override Component? Render() =>
        Header.Class("sticky top-0 z-30 bg-background/85 backdrop-blur-md")[
            Div.Class("mx-auto flex h-13 max-w-[80rem] items-center justify-between pr-2 pl-4 lg:h-14 lg:px-6")[
                A.Href("/").Class("flex items-center gap-1.5 text-[1.0625rem] font-semibold tracking-[-0.02em]")[
                    Svg.ViewBox("22 6 80 108").Width("13").Height("18").Class("text-(--lit)").Aria("hidden", "true")[SvgPath.D("M72 14 L30 64 L54 64 L48 106 L94 54 L68 54 Z").Fill("currentColor")], "Rask"],
                Nav.Class("flex items-center gap-0.5").Aria("label", "Site")[
                    Ui.Button.Ghost.Href("https://rask.sh/docs/")["Docs"],
                    Ui.Button.Ghost.Href("https://github.com/pal-tamas/rask")["GitHub"],
                    Ui.Button.Ghost.Icon.Data("theme", "").Aria("label", "Light or dark")[Lucide.Moon.Class("dark:hidden"), Lucide.Sun.Class("hidden dark:block")]]]];
}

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

    protected override Component? Render() =>
    [
        Section.Class("start mx-auto max-w-[80rem] px-4 pt-18 lg:grid lg:grid-cols-[1fr_2fr] lg:gap-10 lg:px-6 lg:pt-28")[
            Heading("Start your own"),
            Ul.Class("mt-5 lg:mt-0")[
                Start.Select((s, at) => Li.Key(s.Line)[
                    at == 0 ? null : Ui.Separator,
                    Ui.Item.Sm.Class("px-0")[
                        Ui.ItemContent[Ui.ItemTitle.Class("font-mono")[Code.Class("font-mono text-[0.8125rem] whitespace-nowrap").Id("cmd-" + at)[s.Line]], Ui.ItemDescription[s.Says]],
                        Ui.ItemActions[Ui.Button.Ghost.IconSm.Aria("label", "Copy " + s.Line).Data("rask-copy", "cmd-" + at)[Lucide.Copy.Class("in-data-copied:hidden"), Lucide.Check.Class("hidden in-data-copied:block")]]]])]],
        Section.Class("mx-auto max-w-[80rem] px-4 pt-18 lg:grid lg:grid-cols-[1fr_2fr] lg:gap-10 lg:px-6 lg:pt-28")[
            Heading("Also in the box"),
            Ui.ItemGroup.Class("mt-5 grid gap-2 sm:grid-cols-2 lg:mt-0")[
                Rest.Select(r => Ui.Item.Outline.Sm.Key(r.Name).Href($"https://rask.sh/docs/guides/{r.To}/")[
                    Ui.ItemMedia.Icon[r.Icon],
                    Ui.ItemContent[Ui.ItemTitle[r.Name], Ui.ItemDescription[r.Says]],
                    Ui.ItemActions[Lucide.ChevronRight.Class("size-4 text-muted-foreground")]])]],
        Footer.Class("mx-auto mt-18 flex max-w-[80rem] items-center gap-1 px-4 pt-4 pb-10 text-sm text-muted-foreground lg:mt-28 lg:px-6")[
            Span.Class("mr-auto")["Rask is free, MIT licensed."],
            Ui.Button.Link.Sm.Href("https://github.com/pal-tamas/rask")["Source"],
            Ui.Button.Link.Sm.Href("https://rask.sh/llms.txt")["llms.txt"]]
    ];

    private static Component Heading(string text) => H2.Class("text-2xl font-semibold tracking-[-0.025em] lg:text-3xl")[text];
}
