namespace Parcels;

/// <summary>A list with what a page has around it and in it, for what is left of it on paper.</summary>
[Route("/paper")]
public sealed partial class PaperPage : Component
{
    protected override Component? Render() =>
        Ui.SidebarProvider[
            Ui.Sidebar[Ui.SidebarContent["The menu"]],
            Ui.SidebarInset[
                Header["The header"],
                Main[
                    Ui.Button.Id("new")["New"],
                    Ui.Button.Id("signed").Class("print:inline-flex!")["Signed by"],
                    Ui.Table[
                        Ui.TableHeader[Ui.TableRow[
                            Ui.TableHead.Id("sorted").Aria("sort", "ascending")[Ui.Button.Ghost["Number", Lucide.ArrowUp]],
                            Ui.TableHead.Id("unsorted").Aria("sort", "none")[Ui.Button.Ghost["Place", Lucide.ChevronsUpDown]],
                            Ui.TableHead["Paid"]]],
                        Ui.TableBody[Ui.TableRow[
                            Ui.TableCell["7"], Ui.TableCell["Porto"], Ui.TableCell[Ui.Checkbox.Id("paid").Checked().Aria(("label", "Paid")), Ui.Badge.Id("state")["Late"]]]]
                    ],
                    Ui.Accordion[Ui.AccordionItem[Ui.AccordionTrigger["Terms"], Ui.AccordionContent["Thirty days."]]]
                ]
            ]
        ];
}
