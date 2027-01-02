using Microsoft.AspNetCore.Authorization;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Routing;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.E2E.Tests.Infrastructure;

using Ui = Rask.Old.Ui;

/// <summary>
///     The app a whole page a pick was reported from, as its sources write it: a sidebar layout with the toasts
///     and the leave dialog, a page that reads what it edits in <c>OnUpdated</c>, and the editor as its keyed child.
/// </summary>
public sealed partial class YardApp : Component
{
    protected override Component? HeadAssets =>
    [
        Meta.Charset("utf-8"),
        Meta.Name("viewport").Content("width=device-width, initial-scale=1"),
        Base.Href("/uj/"),
        AppearanceScript,
        Ui.SidebarScript,
        Markup.Title["Fleet"],
    ];

    protected override Component Shell(Component head, Component body) =>
        Html.Lang("hu")[
            head,
            Body.Class("min-h-screen bg-white dark:bg-zinc-800")[body]];

    protected override Component? Render() => Router;
}

// Not at "/": the built-in 404 nests under the root layout, so a guarded layout there would answer every other
// suite's unrouted page in this assembly with a challenge.
[Authorize]
[Route("/yard")]
public sealed partial class YardLayout(IUserProvider users, RouteState route) : Component
{
    protected override Component? HeadAssets => Title[route.Title is { } title ? title + " | Fleet" : "Fleet"];

    private const string Ground = "border-zinc-200 bg-zinc-50 dark:border-zinc-700 dark:bg-zinc-900";

    protected override Component? Render() =>
    [
        Ui.Sidebar.Sticky(true).Collapsible(Ui.SidebarCollapsible.Mobile).Class("border-e " + Ground)[
            Ui.SidebarHeader[Ui.SidebarBrand.Name("Fleet").Href(Routes.YardListPage()), Ui.SidebarCollapse],
            Ui.Text.Id("partner").Class("px-2 sidebar-rail:hidden")["Partner"],
            Ui.SidebarNav.Class("min-h-0 flex-1 overflow-y-auto")[
                Ui.SidebarItem.Key("yards").Icon(Ui.IconName.Home).Href(Routes.YardListPage()).Current(true)["Raktárok"]
            ],
            Ui.Dropdown.Top.Start[
                Ui.SidebarProfile.Name(users.Current.Identity?.Name ?? string.Empty),
                Ui.Menu[Ui.MenuItem.Icon(Ui.IconName.ArrowRightStartOnRectangle).Href(Routes.YardListPage())["Kijelentkezés"]]
            ]
        ],
        Ui.Header.Class("border-b " + Ground)[
            Div.Class("lg:hidden")[Ui.SidebarToggle.Inset(Ui.Position.Left)],
            Ui.Breadcrumbs[
                Ui.BreadcrumbsItem.Key("home").Href(Routes.YardListPage()).Icon(Ui.IconName.Home),
                Ui.BreadcrumbsItem.Key("page")[route.Title ?? string.Empty]
            ],
            Ui.Spacer,
            null
        ],
        Ui.Main[Outlet],
        Ui.Toast,
        Ui.ConfirmLeave.Stay("Nem").Leave("Igen"),
        Footer[P.Id("ready")["ready"]],
    ];
}

[Route("yards")]
[ParentRoute(typeof(YardLayout))]
public sealed partial class YardListPage : Component
{
    protected override Component? Render() => P.Id("yards")["Nincs raktár"];
}

/// <summary>The twelve lines the report was narrowed to, under the layout: a keyed multiple listbox alone in a div.</summary>
[Route("why-in")]
[ParentRoute(typeof(YardLayout))]
[Authorize]
public sealed partial class WhyInPage : Component
{
    private List<string> _picked = [];

    protected override Component? Render() =>
        Div.Class("max-w-lg p-6")[
            Ui.Select.Key("list").Values((ICollection<string>)[.. _picked]).Listbox.Multiple().Placeholder("Válasszon…")
                .OnChange((ICollection<string> ids) => { _picked = [.. ids]; })[
                new[] { "Glock", "Beretta", "Walther" }.Select(name => Ui.SelectOption.Key(name).Value(name)[name])
            ]
        ];
}

[Route("yards/new")]
[ParentRoute(typeof(YardLayout))]
[Authorize(Roles = "admin")]
public sealed partial class NewYardPage : Component
{
    protected override string? PageTitle => "Új raktár";

    protected override Component? Render() => [Ui.Heading.Level(1).Xl.Class("mb-6")[PageTitle], YardEditorShape];
}

[Route("yards/{Id}")]
[ParentRoute(typeof(YardLayout))]
[Authorize(Roles = "admin")]
public sealed partial class EditYardPage : Component
{
    private string? _saved;
    private bool _read;

    public string Id { get; set; } = string.Empty;

    protected override string? PageTitle => _saved is null ? null : $"{_saved} módosítása";

    protected override async Task OnUpdated()
    {
        await Task.Yield();
        _saved = "Keleti";
        _read = true;
    }

    protected override Component? Render() => _read
        ? [Ui.Heading.Level(1).Xl.Class("mb-6")[PageTitle], YardEditorShape.Key(Id).YardId(Id).Saved(_saved)]
        : null;
}

/// <summary>The reported editor, its store stubbed: what it loads arrives in <c>OnMount</c>.</summary>
public sealed partial class YardEditorShape : Component
{
    /// <summary>The yard being changed; none for a new one.</summary>
    public string? YardId { get; set; }

    /// <summary>What the page read for that id.</summary>
    public string? Saved { get; set; }

    private const string Required = "Kötelező kitölteni";

    private Yard _form = new();
    private List<(string Id, string Name)> _shelves = [];
    private List<(string Id, string Name)> _companies = [];
    private bool _missing;
    private bool _confirmingRemoval;
    private string _saved = string.Empty;

    protected override async Task OnMount()
    {
        await Task.Yield();
        _shelves = [("7f1c", "Glock"), ("7f2c", "Beretta"), ("7f3c", "Walther")];
        _companies = [("c1", "Acme"), ("c2", "Globex")];
        _form = new Yard { Name = Saved ?? string.Empty };
        _missing = YardId == "none";
    }

    protected override Component? Render() => _missing
        ? Ui.Callout.Danger.Heading("Nincs ilyen raktár.")
        :
        [
            Form.Model(_form).OnSubmit(Save).ConfirmLeave("Elveti a módosításokat?").Class("max-w-4xl space-y-6")[
                Div.Class("grid max-w-lg gap-6")[
                    Ui.Field[
                        Ui.Label.Badge("Kötelező")["Megnevezés"],
                        Ui.Input.Bind(() => _form.Name).MaxLength(1000).Autofocus(true).ShowValidation(false).Validate(Named),
                        Ui.Error
                    ],
                    Ui.Field[
                        Ui.Label.Badge("Kötelező")["Méret (L)"],
                        Ui.Input.Bind(() => _form.Size).Type(InputType.Number).ShowValidation(false).Validate(Litres),
                        Ui.Error
                    ],
                    Ui.Field[
                        Ui.Label.Badge("Kötelező")["Polcok"],
                        Ui.Select.Bind(() => _form.ShelfIds).Listbox.Multiple().Placeholder("Válasszon…").ShowValidation(false).Validate(AtLeastOne)[
                            _shelves.Select(shelf => Ui.SelectOption.Key(shelf.Id).Value(shelf.Id)[shelf.Name])
                        ],
                        Ui.Error
                    ]
                ],
                Ui.Heading.Level(2).Lg["Virtuális raktárok"],
                Ui.Table[
                    Ui.TableColumns[
                        Ui.TableColumn.Key("name")["Megnevezés"],
                        Ui.TableColumn.Key("size")["Méret (L)"],
                        Ui.TableColumn.Key("critical")["Kritikus szint (L)"],
                        Ui.TableColumn.Key("company")["Cég"],
                        Ui.TableColumn.Key("actions").End[Span.Class("sr-only")["Műveletek"]]
                    ],
                    Ui.TableRows[_form.VirtualYards.Select(Row)]
                ],
                Ui.Button.Key("add-row").Ghost.Icon(Ui.IconName.Plus).OnClick(() => _form.VirtualYards.Add(new VirtualYard()))["Új virtuális raktár"],
                Div.Class("flex gap-2")[
                    Ui.Spacer,
                    Ui.Button.Key("cancel").Ghost["Mégse"],
                    Ui.Button.Key("save").Primary.Submit["Mentés"]
                ]
            ],
            P.Id("saved")[_saved],
            Ui.Dialog.Open(_confirmingRemoval).OnClose(() => { _confirmingRemoval = false; })[Ui.Heading["Raktár törlése"]]
        ];

    private Component Row(VirtualYard row) =>
        Ui.TableRow.Key(row.Key)[
            Ui.TableCell.Class("align-top")[Ui.Field[
                Ui.Input.Bind(() => row.Name).MaxLength(1000).ShowValidation(false).Validate(Named), Ui.Error]],
            Ui.TableCell.Class("align-top")[Ui.Field[
                Ui.Input.Bind(() => row.Size).Type(InputType.Number).ShowValidation(false).Validate(Litres), Ui.Error]],
            Ui.TableCell.Class("align-top")[Ui.Field[
                Ui.Input.Bind(() => row.CriticalLevel).Type(InputType.Number).ShowValidation(false).Validate(Litres), Ui.Error]],
            Ui.TableCell.Class("align-top")[Ui.Field[
                Ui.Select.Bind(() => row.CompanyId).Placeholder("Válasszon…").ShowValidation(false).Validate(Chosen)[
                    _companies.Select(company => Ui.SelectOption.Key(company.Id).Value(company.Id)[company.Name])
                ], Ui.Error]],
            Ui.TableCell.Key("actions").End.Class("align-top")[
                _form.VirtualYards.Count > 1
                    ? Ui.Button.Key("remove-row").Ghost.Sm.Square(true).Icon(Ui.IconName.Trash).Tooltip("Virtuális raktár törlése")
                        .OnClick(() => _form.VirtualYards.Remove(row))
                    : null
            ]
        ];

    private void Save() =>
        _saved = $"{_form.Name}|{string.Join(',', _form.ShelfIds)}|{_form.Size}|{string.Join(';', _form.VirtualYards.Select(row => $"{row.Name},{row.Size},{row.CriticalLevel},{row.CompanyId}"))}";

    private static IEnumerable<string> Named(string value) => string.IsNullOrWhiteSpace(value) ? [Required] : [];

    private static IEnumerable<string> Litres(int? value) => value is >= 1 ? [] : [Required];

    private static IEnumerable<string> AtLeastOne(ICollection<string> shelves) => shelves.Count > 0 ? [] : [Required];

    private static IEnumerable<string> Chosen(string id) => id.Length > 0 ? [] : [Required];

    private sealed class Yard
    {
        public string Name { get; set; } = string.Empty;

        public int? Size { get; set; }

        public List<string> ShelfIds { get; set; } = [];

        public List<VirtualYard> VirtualYards { get; set; } = [new()];
    }

    private sealed class VirtualYard
    {
        public string Key { get; } = Guid.NewGuid().ToString();

        public string Name { get; set; } = string.Empty;

        public int? Size { get; set; }

        public int? CriticalLevel { get; set; }

        public string CompanyId { get; set; } = string.Empty;
    }
}
