using System.Globalization;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Dashboard.Panels;

namespace Rask.Dashboard.Pages;

using Ui = Rask.Old.Ui;

/// <summary>
///     The event catalogue: every event the app hears, who raises it, who hears it and how — and for a durable handler its
///     outbox backlog: how many wait, how many are backing off, how many are dead letters, and how long the oldest has
///     waited. A dead letter is replayed from the outbox queue.
/// </summary>
[Route("events")]
[ParentRoute(typeof(DashboardLayout))]
public sealed partial class EventsPage(IEventsPanelReader events, OpsOptions options) : PollingPanel
{
    private IReadOnlyList<EventHandlerRow> _rows = [];

    /// <inheritdoc />
    protected override OpsOptions Options => options;

    /// <inheritdoc />
    protected override async Task<object?> Load(CancellationToken cancellationToken)
    {
        _rows = await events.Rows(cancellationToken);
        return string.Join('|', _rows.Select(static r => $"{r.Event}:{r.Handler}:{r.Pending}:{r.Retrying}:{r.DeadLetters}"));
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (IsLoading)
        {
            return DashboardLoading;
        }

        return [
            DashboardHeading.Title("Events"),
            DashboardError.Message(LoadError),
            Div.Class("grid gap-4 sm:grid-cols-3")[
                DashboardMetric.Key("handlers").Label("Handlers").Value(_rows.Count.ToString(CultureInfo.CurrentCulture)),
                DashboardMetric.Key("pending").Label("Waiting").Value(_rows.Sum(static r => r.Pending).ToString(CultureInfo.CurrentCulture)),
                DashboardMetric
                    .Key("dead")
                    .Label("Dead letters")
                    .Value(_rows.Sum(static r => r.DeadLetters).ToString(CultureInfo.CurrentCulture))
                    .Caption("replayed from the outbox queue")
            ],
            Catalogue(),
            DashboardParked.Parked(IsParked).Resume(Resume),
        ];
    }

    private Component Catalogue()
    {
        if (_rows.Count == 0)
        {
            return Ui.Card[
                DashboardEmpty
                    .Title("Nothing hears an event")
                    .Detail("A static Task On(E e) on an aggregate or a static class, or an On(E e) on a component, appears here.")
            ];
        }

        return Ui.Table.Class("w-full min-w-130 md:min-w-160").AriaLabel("Event handlers")[
            Ui.TableColumns[
                Ui.TableColumn["Event"],
                Ui.TableColumn.Class("w-48 hidden md:table-cell")["Raised by"],
                Ui.TableColumn.Class("w-40")["Handler"],
                Ui.TableColumn.Class("w-24")["Runs"],
                Ui.TableColumn.Class("w-20")["Waiting"],
                Ui.TableColumn.Class("w-20 hidden md:table-cell")["Retrying"],
                Ui.TableColumn.Class("w-20")["Dead"],
                Ui.TableColumn.Class("w-24 hidden md:table-cell")["Lag"]
            ],
            Ui.TableRows[
                _rows.Select(r => Ui.TableRow.Key($"{r.Event}|{r.Handler}|{r.Kind}")[
                    Ui.TableCell.Variant(Ui.TableCellVariant.Strong).Class("font-mono")[r.Event],
                    Ui.TableCell.Class("hidden md:table-cell")[r.RaisedBy],
                    Ui.TableCell.Class("font-mono")[r.Handler],
                    Ui.TableCell[Ui.Badge.Sm[r.Kind]],
                    Ui.TableCell[r.Pending.ToString(CultureInfo.CurrentCulture)],
                    Ui.TableCell.Class("hidden md:table-cell")[r.Retrying.ToString(CultureInfo.CurrentCulture)],
                    Ui.TableCell[
                        r.DeadLetters > 0
                            ? A.Href(Routes.QueuePage("outbox").Path)[r.DeadLetters.ToString(CultureInfo.CurrentCulture)]
                            : "0"
                    ],
                    Ui.TableCell.Class("hidden md:table-cell")[r.Lag is { } lag ? DashboardParts.Duration(lag) : "—"]
                ])
            ]
        ];
    }
}
