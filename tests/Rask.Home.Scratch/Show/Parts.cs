using Todos;

namespace TodoApp;

/// <summary>The site's bar, on the new kit.</summary>
internal sealed partial class Bar : Component
{
    protected override Component? Render() =>
        Header.Class("bar")[
            Div.Class("bar-in")[
                A.Href("/").Class("brand")[Svg.ViewBox("22 6 80 108").Width("13").Height("18").Aria("hidden", "true")[SvgPath.D("M72 14 L30 64 L54 64 L48 106 L94 54 L68 54 Z").Fill("currentColor")], "Rask"],
                Nav.Class("flex items-center gap-1")[
                    Ui.Button.Ghost.Sm.Href("https://rask.sh/docs/")["Docs"],
                    Ui.Button.Ghost.Sm.Href("https://github.com/pal-tamas/rask")["GitHub"],
                    Ui.Button.Ghost.IconSm.Class("theme").Aria("label", "Light or dark")[Lucide.Moon]]]];
}

/// <summary>What stands under every direction: the start, what else comes with it, the foot.</summary>
internal sealed partial class Below : Component
{
    private static readonly (string Name, string Says, string To)[] Rest =
    [
        ("Sign-in", "Accounts, roles, password resets", "auth"),
        ("Jobs", "Work that runs later, or every night", "jobs"),
        ("Mail", "Written as components, sent after the save", "mail"),
        ("Files", "Uploads, kept with your data", "file-storage"),
        ("Events", "One save leads to the next", "outbox"),
        ("Tests", "The page and its database, in memory", "testing"),
        ("Deploy", "One command to a server of yours", "deployment"),
    ];

    protected override Component? Render() =>
    [
        Section.Class("sec start")[
            H2["Make your own."],
            Div.Class("cmds")[
                Cmd("curl -sSL https://rask.sh/rask.sh | sh", "installs it"),
                Cmd("rask new Todos", "makes an app"),
                Cmd("rask dev", "runs it, and follows what you type")]],
        Section.Class("sec")[
            H2["Also in the box."],
            Div.Class("rest")[
                Rest.Select(r => A.Key(r.Name).Href($"https://rask.sh/docs/guides/{r.To}/")[
                    B[r.Name], Span[r.Says], Lucide.ArrowRight])]],
        Footer.Class("foot")[Span["Rask is free, MIT licensed."], A.Href("https://github.com/pal-tamas/rask")["Source"], A.Href("https://rask.sh/llms.txt")["llms.txt"]]
    ];

    private static Component Cmd(string line, string says) => Div.Key(line).Class("cmd")[Code[line], Span[says]];
}

/// <summary>The app itself: the page of the file, drawn here.</summary>
internal sealed partial class Running : Component
{
    protected override Component? Render() => Div.Class("app").Data(("app", ""))[TodosPage];
}
