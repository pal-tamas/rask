namespace Rask.Site.Kit;

public sealed partial class AttachmentGroupExample : Component
{
    private static readonly Item[] Items =
    [
        new("briefing-notes.pdf", "PDF · 1.4 MB", Lucide.FileText),
        new("workspace.png", "PNG · 820 KB", Src: "/img/picture.svg"),
        new("customers.csv", "CSV · 18 KB", Lucide.Table),
        new("renderer.tsx", "TSX · 12 KB", Lucide.FileCode),
    ];

    protected override Component? Render() =>
        Div.Class("mx-auto w-full max-w-sm py-12")[
            Ui.AttachmentGroup.Class("w-full")[
                Items.Select(item => Ui.Attachment.Key(item.Name).Class("w-64")[
                    item.Src is { } src ? Ui.AttachmentMedia.Image[Img.Src(src).Alt(item.Name)] : Ui.AttachmentMedia[item.Icon],
                    Ui.AttachmentContent[
                        Ui.AttachmentTitle[item.Name],
                        Ui.AttachmentDescription[item.Meta]
                    ],
                    Ui.AttachmentActions[
                        Ui.AttachmentAction.Aria("label", $"Remove {item.Name}")[Lucide.X]
                    ]
                ])
            ]
        ];

    private sealed record Item(string Name, string Meta, Component? Icon = null, string? Src = null);
}
