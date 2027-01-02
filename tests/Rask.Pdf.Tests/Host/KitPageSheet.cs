using System.Globalization;
using Rask.Core;

namespace Rask.Pdf.Tests.Host;

// An app page drawn with the kit and nothing else: the sidebar, the header, buttons, a badge, an accordion with a closed
// item and a table over several pages with its pager — on an app's sheet, as a page links it.
public sealed partial class KitPageSheet : Component
{
    protected override Component? Render() =>
        Div[
            Style[Raw.Value(KitSheet.Css)],
            Style[Raw.Value("body { font-family: Inter, sans-serif; margin: 0; }")],
            Ui.SidebarProvider[
                Ui.Sidebar[Ui.SidebarContent[Ui.SidebarMenu[Ui.SidebarMenuItem[Ui.SidebarMenuButton.Href("#")["Oldalsáv menüpont"]]]]],
                Ui.SidebarInset[
                    Header[Ui.SidebarTrigger, P["Fejléc felirat"]],
                    Div[
                        H1["Szállítások"],
                        Div[Ui.Button["Mentés gomb"], Ui.Badge["Admin"]],
                        Ui.Accordion[
                            Ui.AccordionItem.Value("open")[Ui.AccordionTrigger["Nyitott tétel"], Ui.AccordionContent["Nyitott tartalom."]],
                            Ui.AccordionItem.Value("shut")[Ui.AccordionTrigger["Zárt tétel"], Ui.AccordionContent["Zárt tartalom, nyomtatva látszik."]]
                        ],
                        Ui.Table[
                            Ui.TableHeader[Ui.TableRow[Ui.TableHead[Ui.Button.Ghost["Számlaszám"]], Ui.TableHead["Megjegyzés"], Ui.TableHead["Összeg"]]],
                            Ui.TableBody[Enumerable.Range(1, 90).Select(Row)],
                            Ui.TableFooter[Ui.TableRow[Ui.TableCell["Mindösszesen"], Ui.TableCell, Ui.TableCell["5\u00a0118\u00a0750\u00a0Ft"]]]
                        ],
                        Ui.Pagination[Ui.PaginationContent[Ui.PaginationItem[Ui.PaginationLink.Href("#")["Lapozó"]]]]
                    ]
                ]
            ]
        ];

    private static Component Row(int number) => Ui.TableRow.Key(number)[
        Ui.TableCell[$"SZ-{number:D5}"],
        Ui.TableCell[number % 10 == 0
            ? "Hosszú megjegyzés, amely a képernyőn egy sorban marad és levágódna, papíron viszont tördelve kifér a hasábba."
            : "Rendben"],
        Ui.TableCell[(number * 1250).ToString("N0", CultureInfo.InvariantCulture) + " Ft"]
    ];
}
