namespace Rask.Site.Kit;

/// <summary>A page of the kit: what the component is, the text and the examples, its sections beside them, and the pages before and after it.</summary>
public sealed partial class KitPage : Component
{
    /// <summary>Which one: <c>button</c>.</summary>
    public required string Name { get; set; }

    /// <summary>The address of a page of the kit by its name.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    /// <summary>The address of an example alone, for one that needs a window of its own.</summary>
    public required Func<string, RouteUrl> View { get; set; }

    protected override Component? Render()
    {
        if (KitPages.Find(Name) is not { } page)
        {
            return Ui.Empty[Ui.EmptyHeader[Ui.EmptyMedia.Icon[Lucide.Search], Ui.EmptyTitle["No page of that name"], Ui.EmptyDescription["The kit has no component called ", Markup.Code[Name], "."]]];
        }

        var at = KitPages.All.TakeWhile(other => !ReferenceEquals(other, page)).Count();
        var (before, after) = (at > 0 ? KitPages.All[at - 1] : null, at < KitPages.All.Count - 1 ? KitPages.All[at + 1] : null);
        return Div.Class("flex min-w-0 gap-10")[
            Article.Class("mx-auto min-w-0 max-w-3xl flex-1")[
                Header.Class("mb-8 flex items-start justify-between gap-4")[
                    Div.Class("flex flex-col gap-2")[
                        H1.Class("text-3xl font-semibold tracking-tight")[page.Title],
                        P.Class("text-[0.9375rem] text-muted-foreground sm:text-base")[page.Description]
                    ],
                    Div.Class("flex shrink-0 gap-2 pt-1 max-sm:hidden")[Step(before, Lucide.ArrowLeft, "Previous"), Step(after, Lucide.ArrowRight, "Next")]
                ],
                KitDocument.Name(Name).Markdown(KitPages.Body(Name)).Address(Address).View(View),
                Nav.Class("mt-14 flex justify-between gap-4").Aria("label", "Pages before and after")[
                    before is null ? Span : Ui.Button.Secondary.Sm.Href(Address.Invoke(before.Address))[Lucide.ArrowLeft, before.Title],
                    after is null ? null : Ui.Button.Secondary.Sm.Href(Address.Invoke(after.Address))[after.Title, Lucide.ArrowRight]
                ]
            ],
            Aside.Class("sticky top-24 max-h-[calc(100dvh-7rem)] w-52 shrink-0 self-start overflow-y-auto text-sm max-xl:hidden")[
                Nav.Aria("label", "On this page")[
                    P.Class("mb-2 text-xs font-medium text-muted-foreground")["On this page"],
                    Ul.Class("flex flex-col gap-1.5")[page.Headings.Select(h => Li.Key(h.Id).Class(h.Level == 3 ? "pl-4" : null)[
                        NavLink.Href($"{Address.Invoke(Name)}#{h.Id}").Class("text-muted-foreground no-underline transition-colors hover:text-foreground [&.active]:font-medium [&.active]:text-foreground")[h.Text]])]
                ]
            ]
        ];
    }

    private Component? Step(KitPageEntry? to, LucideIcon icon, string word) =>
        to is null ? null : Ui.Button.Secondary.IconSm.Href(Address.Invoke(to.Address)).Aria("label", $"{word}: {to.Title}")[icon];
}
