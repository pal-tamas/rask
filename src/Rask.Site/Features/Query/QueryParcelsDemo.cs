using System.Globalization;
using Rask.Core.Routing;

namespace Rask.Site.Features;

// Queries and a command on one small page, none of which loads anything by hand:
//   1. a query that follows the URL's ?page=, keeping the old page on screen while the next loads,
//   2. a query that reads nothing until a parcel is picked,
//   3. a query over a search box's word,
//   4. a command whose state is per row, and which reads the page and the pick again once a parcel ships.
public sealed partial class QueryParcelsDemo(RouteState route, ParcelStore store) : Component
{
    private int? _picked;
    private string _contents = "book";

    // 1. Keyed by the page it reads: a new ?page= is a new read, and the old page stays on screen until it lands.
    private Query<ParcelPage> Parcels => Query(ct => store.PageAsync(PageNumber, ct));

    // 2. Nothing to read until a parcel is picked.
    private Query<Parcel?> Picked => Query(ct => _picked is { } id ? store.FindAsync(id, ct) : Task.FromResult<Parcel?>(null));

    // 3. Read again whenever the word changes.
    private Query<IReadOnlyList<Parcel>> Search => Query(ct => store.SearchAsync(_contents, ct));

    // 4. One command for every row: IsRunning(id) is that row's own.
    private Command<int> Ship => Command(async (int id) =>
    {
        await store.ShipAsync(id);
        await Task.WhenAll(Parcels.Reload(), Picked.Reload());
    });

    // A demo is not a routed page, so it reads ?page= from the route rather than through [QueryParam].
    private int PageNumber =>
        route.Query.TryGetValue("page", out var values) && int.TryParse(values.FirstOrDefault(), CultureInfo.InvariantCulture, out var page) && page > 0
            ? page
            : 1;

    protected override Component? Render()
    {
        var parcels = Parcels;
        var pages = parcels.Data?.Pages ?? 1;

        return Div.Id("query-demo").Class("flex flex-col gap-4")[
            Div.Class("flex gap-2 items-center flex-wrap")[
                Ui.Button.Id("query-prev").Disabled(PageNumber <= 1).OnClick(() => GoTo(PageNumber - 1))["Previous"],
                Span.Id("query-page")[$"Page {PageNumber} of {pages}"],
                Ui.Button.Id("query-next").Disabled(PageNumber >= pages).OnClick(() => GoTo(PageNumber + 1))["Next"],
                Span.Id("query-status").Class("text-zinc-500 dark:text-white/70 text-sm")[
                    parcels.State switch
                    {
                        Pending => "loading…",
                        Loaded<ParcelPage> { IsPlaceholder: true } => "showing the previous page",
                        _ => "fresh",
                    }]
            ],
            Ui.Table.Id("query-rows").Aria("busy", parcels.Data is null ? "true" : "false")[Ui.TableRows[
                parcels.Data is { } page ? page.Rows.Select(Row) : Enumerable.Range(0, ParcelStore.PageSize).Select(Placeholder)]],
            Div.Class("flex flex-col gap-1")[
                Strong["Picked parcel"],
                P.Id("query-picked").Class("mb-0")[Picked.State switch
                {
                    _ when _picked is null => "Nothing picked — pick a parcel to load it.",
                    Loaded<Parcel?> { IsPlaceholder: false, Data: { } p } => $"#{p.Id} to {p.Recipient}: {p.Contents}, {(p.Shipped ? "shipped" : "waiting")}",
                    _ => "loading…",
                }]
            ],
            Div.Class("flex flex-col gap-1")[
                Div.Class("flex gap-2 items-center flex-wrap")[
                    Strong["Parcels holding"],
                    Ui.Button.Id("query-search-books").OnClick(() => _contents = "book")["books"],
                    Ui.Button.Id("query-search-tea").OnClick(() => _contents = "tea")["tea"]
                ],
                P.Id("query-search").Class("mb-0")[Search.State is Loaded<IReadOnlyList<Parcel>> { IsPlaceholder: false, Data: var hits }
                    ? $"{_contents}: " + string.Join(", ", hits.Select(p => $"#{p.Id}"))
                    : "loading…"]
            ]
        ];
    }

    private Component Row(Parcel parcel)
    {
        var shipping = Ship.IsRunning(parcel.Id);
        var shipLabel = shipping ? "shipping…" : "Ship";
        return Ui.TableRow.Key(parcel.Id).Class("query-row")[
            Ui.TableCell[$"#{parcel.Id} {parcel.Recipient} — {parcel.Contents}"],
            Ui.TableCell.End[
                parcel.Shipped
                    ? Ui.Badge.Sm.Color(Ui.Color.Green).Class("query-shipped")["shipped"]
                    : Ui.Button.Sm.Class("query-ship").Disabled(shipping)
                        .OnClick(() => Ship.Run(parcel.Id))[shipLabel],
                " ",
                Ui.Button.Sm.Class("query-pick").OnClick(() => _picked = parcel.Id)["Details"]
            ]
        ];
    }

    // Until the first page arrives, a full page of rows shaped exactly like a waiting parcel's, so the list keeps its
    // height and its markup when the data lands. Only the text and data-loading change.
    private static Component Placeholder(int index) =>
        Ui.TableRow.Key($"placeholder-{index}").Class("query-row").Data("loading", null)[
            Ui.TableCell["loading…"],
            Ui.TableCell.End[
                Ui.Button.Sm.Class("query-ship").Disabled().Loading(false)["Ship"],
                " ",
                Ui.Button.Sm.Class("query-pick").Disabled().Loading(false)["Details"]
            ]
        ];

    private static void GoTo(int page)
    {
        if (page <= 1)
        {
            Go.Without("page").Pushing();
        }
        else
        {
            Go.With("page", page.ToString(System.Globalization.CultureInfo.InvariantCulture)).Pushing();
        }
    }
}
