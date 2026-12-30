using Rask.Shadcn;

namespace Parcels.Docs;

public sealed partial class CollapsibleFileTreeExample : Component
{
    private sealed record File(string Name, params File[] Files);

    private static readonly File[] Tree =
    [
        new("components",
            new File("ui", new File("button.tsx"), new File("card.tsx"), new File("dialog.tsx"), new File("input.tsx"), new File("select.tsx"), new File("table.tsx")),
            new File("login-form.tsx"), new File("register-form.tsx")),
        new("lib", new File("utils.ts"), new File("cn.ts"), new File("api.ts")),
        new("hooks", new File("use-media-query.ts"), new File("use-debounce.ts"), new File("use-local-storage.ts")),
        new("types", new File("index.d.ts"), new File("api.d.ts")),
        new("public", new File("favicon.ico"), new File("logo.svg"), new File("images")),
        new("app.tsx"), new("layout.tsx"), new("globals.css"), new("package.json"), new("tsconfig.json"), new("README.md"), new(".gitignore"),
    ];

    protected override Component? Render() =>
        Ui.Card.Sm.Class("mx-auto w-full max-w-[16rem] gap-2")[
            Ui.CardHeader[
                Ui.Tabs.Value("explorer")[
                    Ui.TabsList.Class("w-full")[Ui.TabsTrigger.Value("explorer")["Explorer"], Ui.TabsTrigger.Value("settings")["Outline"]]
                ]
            ],
            Ui.CardContent[Div.Class("flex flex-col gap-1")[Tree.Select(Drawn)]]
        ];

    private static Component Drawn(File file) =>
        file.Files is []
            ? Ui.Button.Variant(Ui.ButtonVariant.Link).Sm.Key(file.Name).Class("w-full justify-start gap-2 text-foreground")[Lucide.File, Span[file.Name]]
            : Ui.Collapsible.Key(file.Name)[
                Ui.CollapsibleTrigger[
                    Ui.Button.Ghost.Sm.Class("group w-full justify-start transition-none hover:bg-accent hover:text-accent-foreground")[
                        Lucide.ChevronRight.Class("transition-transform group-aria-expanded:rotate-90"), Lucide.Folder, file.Name
                    ]
                ],
                Ui.CollapsibleContent.Class("mt-1 ml-5")[Div.Class("flex flex-col gap-1")[file.Files.Select(Drawn)]]
            ];
}
