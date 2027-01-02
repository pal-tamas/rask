using Rask.Core;
using Rask.Core.Routing;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.Tests.Infrastructure;

/// <summary>
///     Pages whose parts are joined by ids the kit makes up — a tooltip and its trigger, a label and its
///     control, a menu and its button — and which read what they show in an awaited <c>OnUpdated</c>, as the
///     list page a first response without <c>aria-describedby</c> was reported from does.
/// </summary>
public sealed partial class IdLinkApp : Component
{
    protected override Component? HeadAssets => Title["id links"];

    protected override Component? Render() => Router;
}

/// <summary>How a read of <see cref="IdLinkStore" /> comes back.</summary>
public enum IdLinkRead
{
    /// <summary>Already there: the hook never leaves the walk.</summary>
    Synchronous,

    /// <summary>After a <c>Task.Yield()</c>.</summary>
    Yielded,

    /// <summary>After a millisecond.</summary>
    Delayed,

    /// <summary>When a pool thread says so.</summary>
    FromAPoolThread,

    /// <summary>When the test lets it go.</summary>
    Held,
}

/// <summary>What the pages read: rows, then how many there are in all — two reads, one after the other.</summary>
public sealed class IdLinkStore
{
    public const int RowCount = 25;

    private TaskCompletionSource? _held;
    private int _heldReads;

    public IdLinkRead Read { get; set; } = IdLinkRead.Delayed;

    /// <summary>Holds every read from now until <see cref="Release" />.</summary>
    public void Hold()
    {
        Volatile.Write(ref _heldReads, 0);
        _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Read = IdLinkRead.Held;
    }

    /// <summary>Completes once <paramref name="reads" /> reads have started since the last <see cref="Hold" />.</summary>
    public Task ReadsStarted(int reads) =>
        Rask.TestSupport.WaitFor.True(() => Volatile.Read(ref _heldReads) >= reads, "the held reads to start");

    /// <summary>Lets the held reads go; a later read is held again until the next release.</summary>
    public void Release() =>
        Interlocked.Exchange(ref _held, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously))?.TrySetResult();

    public async Task<string[]> Rows()
    {
        await Come().ConfigureAwait(false);
        return [.. Enumerable.Range(1, RowCount).Select(static n => "Norma " + n)];
    }

    public async Task<int> Count()
    {
        await Come().ConfigureAwait(false);
        return RowCount;
    }

    private Task Come()
    {
        switch (Read)
        {
            case IdLinkRead.Synchronous:
                return Task.CompletedTask;
            case IdLinkRead.Yielded:
                return Yielded();
            case IdLinkRead.Delayed:
                return Task.Delay(1);
            case IdLinkRead.FromAPoolThread:
                var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                ThreadPool.QueueUserWorkItem(static state => ((TaskCompletionSource)state!).TrySetResult(), source);
                return source.Task;
            default:
                Interlocked.Increment(ref _heldReads);
                return _held!.Task;
        }
    }

    private static async Task Yielded() => await Task.Yield();
}

[Route("/id-links")]
public sealed partial class IdLinkLayout(RouteState route) : Component
{
    protected override Component? HeadAssets => Title[route.Title is { } title ? title + " | id links" : "id links"];

    protected override Component? Render() =>
    [
        Header[Ui.Breadcrumb[Ui.BreadcrumbList[route.Title is { } t ? Ui.BreadcrumbItem[Ui.BreadcrumbPage[t]] : null]]],
        Main[Outlet],
    ];
}

/// <summary>
///     The reported list: a table whose rows arrive from two awaited reads, each ending in a pencil and a bin
///     named by the tooltip the button's own step wraps it in, an eye inside a tooltip the page wrote, and a
///     button with words of its own, which its tooltip describes.
/// </summary>
[Route("rows")]
[ParentRoute(typeof(IdLinkLayout))]
public sealed partial class IdLinkRowsPage(IdLinkStore store) : Component
{
    /// <summary>The buttons in a row with a tooltip, each described by it.</summary>
    public const int DescribedPerRow = 4;

    private string[] _rows = [];
    private int _total;
    private bool _read;

    protected override string? PageTitle => "Korrekciós normák";

    protected override async Task OnUpdated()
    {
        var rows = await store.Rows();
        var total = await store.Count();

        (_rows, _total, _read) = (rows, total, true);
    }

    protected override Component? Render() =>
    [
        H1.Class("mb-6")[PageTitle],
        Ui.Table[
            Ui.TableHeader[Ui.TableRow[Ui.TableHead["Megnevezés"], Ui.TableHead.Key("actions")]],
            Ui.TableBody[
                _rows.Select((name, index) => Ui.TableRow.Key(index)[
                    Ui.TableCell[name],
                    Ui.TableCell[Actions(index)]
                ])
            ]
        ],
        _read ? P.Id("total")[$"{_total}"] : null,
    ];

    internal static Component Tip(string words, Component on) => Ui.Tooltip[Ui.TooltipTrigger[on], Ui.TooltipContent[words]];

    private static Component Actions(int index) =>
        Div.Class("flex justify-end gap-1")[
            Tip("Módosítás", Ui.Button.Ghost.IconSm.Href(Routes.IdLinkKitPage())[Lucide.Pencil]),
            Tip("Törlés", Ui.Button.Ghost.IconSm.OnClick(static () => { })[Lucide.Trash]),
            Tip("Megnyitás", Ui.Button.Ghost.IconSm[Lucide.Eye]),
            Tip("A " + (index + 1) + ". sor másolása", Ui.Button.Ghost.Sm["Másolás"])
        ];
}

/// <summary>
///     One of each kit component that joins two elements by an id it made up, shown once a read is back and
///     beside a few that are there from the first wave on.
/// </summary>
[Route("kit")]
[ParentRoute(typeof(IdLinkLayout))]
public sealed partial class IdLinkKitPage(IdLinkStore store) : Component
{
    private string[] _rows = [];
    private bool _read;
    private string _email = "";
    private string _plan = "free";
    private string _tab = "profile";

    protected override string? PageTitle => "Kit";

    protected override async Task OnUpdated()
    {
        var rows = await store.Rows();
        await store.Count();

        (_rows, _read) = (rows, true);
    }

    protected override Component? Render() =>
    [
        H1[PageTitle],
        IdLinkRowsPage.Tip("Beállítások", Ui.Button.Icon[Lucide.Settings]),
        Ui.Field.Key("always")[Ui.FieldLabel["Keresés"], Ui.Input, Ui.FieldDescription["A lista szűrése."]],
        _read ? Linked() : null,
        Ui.Dialog.Key("unnamed").Open(false)[Ui.DialogContent[Ui.DialogTitle["Törlés"], Ui.DialogDescription["Biztos?"]]],
    ];

    private Component Linked() =>
        Div.Key("linked").Class("space-y-6")[
            Ui.Field.Key("email").Data(("invalid", "true"))[
                Ui.FieldLabel["Email"],
                Ui.Input.Value(_email).OnChange(v => { _email = v; }),
                Ui.FieldDescription["Például you@example.com."],
                Ui.FieldError["Nem tűnik email címnek."]
            ],
            Ui.Field.Key("username")[Ui.FieldLabel["Felhasználónév"], Ui.Input, Ui.FieldDescription["Nyilvános."]],
            Ui.Field.Key("notes")[Ui.FieldLabel["Megjegyzés"], Ui.Textarea],
            Ui.Field.Key("remember")[Ui.Checkbox.Checked(), Ui.FieldLabel["Emlékezz rám"], Ui.FieldDescription["Ezen az eszközön."]],
            Ui.Field.Key("notify")[Ui.Switch.Checked(), Ui.FieldLabel["Értesítések"], Ui.FieldDescription["Emailben."]],
            Ui.FieldSet.Key("plan")[
                Ui.FieldLegend["Csomag"],
                Ui.RadioGroup.Value(_plan).OnChange(v => { _plan = v; })[
                    Ui.Field[Ui.RadioGroupItem.Value("free"), Ui.FieldLabel["Ingyenes"]],
                    Ui.Field[Ui.RadioGroupItem.Value("team"), Ui.FieldLabel["Csapat"]]
                ]
            ],
            Ui.Field.Key("native")[Ui.FieldLabel["Iparág"], Ui.NativeSelect[_rows.Take(3).Select(name => Ui.NativeSelectOption.Key("native-" + name).Value(name)[name])]],
            Ui.Field.Key("select")[Ui.FieldLabel["Ágazat"], Ui.Select.Items(_rows.Take(3))],
            Ui.Field.Key("combobox")[Ui.FieldLabel["Megye"], Ui.Combobox.Items(_rows.Take(3))],
            Ui.DropdownMenu.Key("options")[
                Ui.DropdownMenuTrigger[Ui.Button["Műveletek"]],
                Ui.DropdownMenuContent[Ui.DropdownMenuItem.Key("rename")["Átnevezés"], Ui.DropdownMenuItem.Key("archive")["Archiválás"]]
            ],
            Ui.Dialog.Key("edit")[
                Ui.DialogTrigger[Ui.Button["Szerkesztés"]],
                Ui.DialogContent[Ui.DialogTitle["Profil"], Ui.DialogDescription["A neve."], Ui.Field[Ui.FieldLabel["Név"], Ui.Input]]
            ],
            Ui.Accordion.Key("faq")[
                Ui.AccordionItem[Ui.AccordionTrigger["Hová szállítanak?"], Ui.AccordionContent["Bárhová."]],
                Ui.AccordionItem[Ui.AccordionTrigger["Módosítható?"], Ui.AccordionContent["Igen."]]
            ],
            Ui.Tabs.Key("tabs").Value(_tab).OnChange(tab => _tab = tab)[
                Ui.TabsList[Ui.TabsTrigger.Value("profile")["Profil"], Ui.TabsTrigger.Value("account")["Fiók"]],
                Ui.TabsContent.Value("profile")["A neve."],
                Ui.TabsContent.Value("account")["Az email címe."]
            ],
            Ui.Popover.Key("more")[Ui.PopoverTrigger[Ui.Button["Bővebben"]], Ui.PopoverContent[Ui.PopoverTitle["Méretek"], Ui.PopoverDescription["Szélesség és magasság."]]],
            Div.Key("tips").Class("flex gap-2")[
                IdLinkRowsPage.Tip("Elmenti a piszkozatot", Ui.Button["Mentés"]),
                Ui.HoverCard[Ui.HoverCardTrigger[A.Href("/id-links/rows")["A lista"]], Ui.HoverCardContent["Minden sor."]]
            ]
        ];
}
