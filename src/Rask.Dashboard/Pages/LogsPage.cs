using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Dashboard.Logging;
using Rask.Logging;

namespace Rask.Dashboard.Pages;

/// <summary>
/// The application's log, in two modes.
/// <para>
/// <b>Live</b> is the in-memory tail and is always available: the buffer raises an event when an entry
/// arrives, so the page renders on a real log line rather than on a timer, and reads no database at all. It
/// is bounded by count and gone on restart.
/// </para>
/// <para>
/// <b>History</b> appears when <c>Rask.Logging</c> is registered, and reads the durable store — paged, with a
/// text search. It polls, but against the log store's own SQLite file rather than the application database,
/// so it never competes with the processors for that write lock.
/// </para>
/// <para>
/// Two modes rather than one merged view because the writer flushes on an interval: the newest lines are in
/// the buffer but not yet on disk. A merged view would have to reconcile that seam on every render, and
/// would quietly disagree with itself for a second at a time.
/// </para>
/// </summary>
[Route("logs")]
[ParentRoute(typeof(DashboardLayout))]
public sealed partial class LogsPage(
    DashboardLogBuffer buffer,
    OpsOptions options,
    TimeProvider timeProvider) : PollingPanel, IDisposable
{
    // The level row's tab for "no minimum": a tab has a name, and the address has no level then.
    private const string AllLevels = "all";

    private bool _subscribed;
    private LogPage _history = LogPage.Empty(1, 1);
    private IReadOnlyList<string> _storedCategories = [];

    /// <summary>Which surface to read, from the query string so a shared link opens the same view.</summary>
    [QueryParam("view")]
    public string? View { get; set; }

    /// <summary>Minimum level to show, from the query string so a filtered view is a shareable link.</summary>
    [QueryParam("level")]
    public string? Level { get; set; }

    /// <summary>Category substring filter, likewise.</summary>
    [QueryParam("category")]
    public string? Category { get; set; }

    /// <summary>Free-text filter over the message and the exception. History only.</summary>
    [QueryParam("q")]
    public string? Query { get; set; }

    /// <summary>The 1-based page of the stored log. History only. Nullable so the factory keeps it optional.</summary>
    [QueryParam("page")]
    public int? Page { get; set; }

    /// <inheritdoc />
    protected override OpsOptions Options => options;

    /// <summary><c>true</c> when a durable store is registered, so History is offered at all.</summary>
    // Logs.IsOn rather than an injected ILogs?: the battery may not be registered, and this page renders
    // "logging is off" instead of failing. Read per call, because a page outlives any one scope.
    private static bool HasStore => Logs.IsOn;

    private bool IsHistory => HasStore && string.Equals(View, "history", StringComparison.OrdinalIgnoreCase);

    private int CurrentPage => Page is > 1 ? Page.Value : 1;

    private LogLevel? MinimumLevel =>
        Enum.TryParse<LogLevel>(Level, ignoreCase: true, out var parsed) ? parsed : null;

    /// <inheritdoc />
    public void Dispose()
    {
        Unsubscribe();
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc />
    protected override Task OnUnmount()
    {
        Unsubscribe();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override async Task<object?> Load(CancellationToken cancellationToken)
    {
        // Subscribed here rather than in Mount because PollingPanel owns Mount: the live tail
        // still pushes, so a log line shows up immediately instead of on the next poll.
        if (!_subscribed)
        {
            buffer.Changed += OnLogged;
            _subscribed = true;
        }

        if (!IsHistory)
        {
            // Live mode reads memory only. Returning the buffer's shape keeps the poll loop's change
            // detection honest without touching a database — an idle app renders nothing.
            var entries = buffer.Snapshot(MinimumLevel, Category);
            return $"live:{entries.Count}:{(entries.Count > 0 ? entries[0].Sequence : 0)}";
        }

        var query = BuildQuery(Level, Category, Query, Page, options.PageSize);
        _history = await Logs.Search(query, cancellationToken).ConfigureAwait(false);

        // A page past the end — a bookmarked ?page= that retention has since trimmed — reads the last page there
        // is, rather than an empty table beside the stored count and a pager that cannot reach it.
        if (_history.Entries.Count == 0 && _history.TotalCount > 0 && _history.Page > _history.PageCount)
        {
            Page = _history.PageCount;
            _history = await Logs
                .Search(BuildQuery(Level, Category, Query, Page, options.PageSize), cancellationToken)
                .ConfigureAwait(false);
        }
        _storedCategories = await Logs.Categories(cancellationToken).ConfigureAwait(false);

        // Total plus the ids on screen: a new entry changes the total, and paging changes the ids.
        return string.Join('|', [$"history:{_history.TotalCount}", .. _history.Entries.Select(e => e.Id)]);
    }

    /// <summary>
    /// Turns the query string into a store query. Pure and static so the mapping — which is where a
    /// filter silently going missing would actually happen — is testable without a rendered page.
    /// <para>
    /// Blank facets become <c>null</c> rather than empty strings: an empty <c>?q=</c> in a shared link
    /// must mean "no text filter", not "match the empty string".
    /// </para>
    /// </summary>
    internal static LogQuery BuildQuery(
        string? level,
        string? category,
        string? search,
        int? page,
        int pageSize) => new()
        {
            MinimumLevel = Enum.TryParse<LogLevel>(level, ignoreCase: true, out var parsed) ? parsed : null,
            Category = Blank(category),
            Search = Blank(search),
            Page = page is > 1 ? page.Value : 1,
            PageSize = pageSize,
        };

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (!options.CaptureLogs && !HasStore)
        {
            return Ui.Card[
                DashboardEmpty
                    .Title("Log capture is off")
                    .Detail("Set CaptureLogs = true on OpsOptions to keep a tail of recent entries, or add "
                    + "Rask.Logging to keep them across restarts.")
            ];
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        return [
            DashboardHeading.Title("Logs").Caption(Caption()).Actions(HasStore ? ModeTabs() : null),
            DashboardError.Message(LoadError),
            Filters(),
            IsHistory ? HistoryBody(now) : LiveBody(now),
            DashboardParked.Parked(IsParked).Resume(Resume),
        ];
    }

    // Deliberately says "at most" for the live tail: the dashboard's own floor is only half the story. The
    // logging pipeline applies the app's `Logging:LogLevel` rules FIRST, so an entry below those never
    // reaches this buffer however low LogMinimumLevel is set. Promising "Information and above" while
    // appsettings.Production.json says Warning is how an operator concludes the panel is broken when it is
    // working exactly as configured.
    private string Caption() => IsHistory
        ? $"{_history.TotalCount} stored entries, kept across restarts"
        : $"at most {options.LogBufferSize} entries, {options.LogMinimumLevel} and above, in memory only";

    // A tab is a button, as Flux's is: the row's choice is part of the address, so choosing one goes there.
    private UiTabs ModeTabs() =>
        Ui.Tabs.Value(IsHistory ? "history" : "live").OnChange(ModeChangedAsync)[
            Ui.Tab.Key("live").Name("live")["Live"],
            Ui.Tab.Key("history").Name("history")["History"]
        ];

    private Task ModeChangedAsync(string view)
    {
        Go.To(Routes.LogsPage(
            View: string.Equals(view, "history", StringComparison.Ordinal) ? "history" : null,
            Level: Level,
            Category: Category));
        return Task.CompletedTask;
    }

    // One row from sm up and one control per line below it, which is what three filters at 360px need: side by
    // side, each is too narrow to show the value it is set to.
    private HTMLDivElement Filters() =>
        Div.Class("flex flex-col gap-3 sm:flex-row sm:flex-wrap sm:items-end")[
            Ui.Tabs.Pills.Value(MinimumLevel?.ToString() ?? AllLevels).OnChange(LevelChangedAsync)[
                LevelPill(null, "All"),
                LevelPill(LogLevel.Information, "Info+"),
                LevelPill(LogLevel.Warning, "Warning+"),
                LevelPill(LogLevel.Error, "Error+")
            ],
            Div.Class("sm:w-64")[CategoryFilter()],
            IsHistory
                ? Div.Class("min-w-0 flex-1 sm:min-w-64")[
                    DashboardSearch.Placeholder("Search message or exception").Value(Query).OnChange(SearchAsync)
                ]
                : null
        ];

    private static UiTab LevelPill(LogLevel? level, string label) =>
        Ui.Tab.Key(label).Name(level?.ToString() ?? AllLevels)[label];

    private Task LevelChangedAsync(string level)
    {
        Go.To(Link(level: string.Equals(level, AllLevels, StringComparison.Ordinal) ? null : level, category: Category));
        return Task.CompletedTask;
    }

    // A native select rather than a drawn list: a real application has dozens of logger categories, and the
    // platform's own picker is keyboard-navigable, needs no script and is the right control on a phone. Only
    // the categories actually present are offered.
    private UiSelect<string>? CategoryFilter()
    {
        var categories = IsHistory ? _storedCategories : buffer.Categories();
        if (categories.Count == 0)
        {
            return null;
        }

        IReadOnlyList<(string Value, string Text)> choices = [("", "All categories"), .. categories.Select(c => (c, c))];

        return Ui.Select
            .Value(Category ?? "")
            .Label("Category")
            .OnChange(CategoryChangedAsync)[
            choices.Select(choice => Ui.SelectOption.Key(choice.Value).Value(choice.Value)[choice.Text])
        ];
    }

    private Task CategoryChangedAsync(string value)
    {
        Go.To(Link(level: Level, category: string.IsNullOrEmpty(value) ? null : value));
        return Task.CompletedTask;
    }

    private Task SearchAsync(string value)
    {
        // Navigate, do not merely reload (#936). The property is declared [QueryParam("q")] and the page
        // calls the result a shareable link, but assigning it and re-rendering left the address bar on
        // the previous URL — so the link in the bar answered a different question than the page on
        // screen, and copying it lost the search. CategoryChangedAsync beside this was already right —
        // this is the same shape.
        Query = string.IsNullOrWhiteSpace(value) ? null : value;
        Page = 1;
        Go.To(Link(level: Level, category: Category, query: Query));
        return Task.CompletedTask;
    }

    /// <summary>
    /// The current view's URL with the given facets. Every filter is carried explicitly so that changing one
    /// composes with the others instead of silently resetting them.
    /// </summary>
    private string Link(string? level, string? category, int? page = null, string? query = null) =>
        Routes.LogsPage(
            View: IsHistory ? "history" : null,
            Level: level,
            Category: category,
            // `query` defaults to null, which for every OTHER caller has to mean "keep what is there"
            // rather than "clear it" — hence the fallback. The search box passes its own value, which is
            // how clearing the box reaches the URL as an absent q rather than as the previous term.
            Query: IsHistory ? query ?? Query : null,
            Page: page is > 1 ? page : null);

    private Component LiveBody(DateTime now) =>
        LogTable(
            [.. buffer.Snapshot(MinimumLevel, Category).Select(ToRow)],
            now,
            DashboardEmpty
                .Title("Nothing captured yet")
                .Detail("Entries appear here as the application logs them — subject to the app's own "
                + "Logging:LogLevel configuration, which filters before the dashboard sees them."),
            pager: null);

    private Component HistoryBody(DateTime now) =>
        LogTable(
            [.. _history.Entries.Select(ToRow)],
            now,
            IsLoading
                ? DashboardLoading
                : DashboardEmpty
                    .Title("Nothing stored matches")
                    .Detail("Either nothing has been logged into the store yet, or no entry matches this filter. "
                    + "Retention drops entries by age and by count."),
            // History's pages are LINKS: paging is navigation, so it stays shareable, back-navigable, and needs no
            // round trip to the server to decide where it goes. The store's page size, not the option: the store
            // caps it, and a pager counting in the option would offer pages past the rows the store can hand back.
            pager: Ui.Pagination
                .Paginator(new UiPaginator
                {
                    Page = CurrentPage,
                    PerPage = _history.PageSize,
                    Total = (int)Math.Min(_history.TotalCount, int.MaxValue),
                })
                .Href(page => Link(Level, Category, page)));

    // One table for both surfaces, so the two modes cannot drift into rendering an entry differently. The message
    // is the one column without a width, and the one that wraps.
    private static Component LogTable(IReadOnlyList<LogRow> rows, DateTime now, Component empty, Component? pager)
    {
        if (rows.Count == 0)
        {
            return Ui.Card[empty];
        }

        var label = pager is null ? "Recent log entries" : "Stored log entries";
        return Ui.Table
                .Class("w-full md:min-w-200")
                .AriaLabel(label)
                .Paginate(pager)[
                Ui.TableColumns[
                    Ui.TableColumn.Class("w-20")["When"],
                    Ui.TableColumn.Class("w-28 hidden md:table-cell")["Level"],
                    Ui.TableColumn.Class("w-56 hidden md:table-cell")["Category"],
                    Ui.TableColumn["Message"]
                ],
                Ui.TableRows[
                    rows.Select(r => Ui.TableRow.Key(r.Key)[
                        Ui.TableCell.Class("align-top")[
                            Span.Title(Format.Moment(r.Timestamp.UtcDateTime))[DashboardParts.Ago(r.Timestamp.UtcDateTime, now)]
                        ],
                        Ui.TableCell.Class("hidden align-top md:table-cell")[LevelBadge(r.Level)],
                        Ui.TableCell.Class("hidden truncate align-top font-mono md:table-cell").Title(r.Category)[r.Category],
                        Ui.TableCell.Variant(Ui.TableCellVariant.Strong).Class("align-top whitespace-normal")[MessageCell(r)]
                    ])
                ]
            ];
    }

    // The stack trace is the reason an error entry is worth surfacing at all, but it would drown the table,
    // so it renders muted beneath the message rather than in a separate view.
    private static HTMLDivElement MessageCell(LogRow row) =>
        Div.Class("grid gap-2")[
            Div.Class("wrap-anywhere")[row.Message],
            // Below md the level and the category have no column of their own: they go under the message they label,
            // which keeps the whole width of a phone for the message.
            Div.Class("flex min-w-0 items-center gap-2 md:hidden")[
                LevelBadge(row.Level),
                Ui.Text.Size(Ui.TextSize.Sm).Class("truncate font-mono").Title(row.Category)[row.Category]
            ],
            row.Exception is { } ex ? DashboardCode.Content(ex).Danger(true) : null,
            ScopeChips(row.Scopes)
        ];

    // One row shape for both surfaces. The live tail has no scopes: it is the in-memory ring buffer, which
    // predates the store and captures only what it is handed. History reads them from the stored row.
    private static LogRow ToRow(DashboardLogEntry entry) => new(
        entry.Sequence, entry.Timestamp, entry.Level, entry.Category, entry.Message, entry.Exception, null);

    private static LogRow ToRow(LogRecord record) => new(
        record.Id, record.Timestamp, record.Level, record.Category, record.Message, record.Exception,
        record.Scopes);

    // The ambient state the entry was written under — the request id, the user id. This is what turns one
    // line into a thread you can pull. Mono badges wrap, because a scope value is a request id and one
    // unbreakable 40-character token is enough to push the whole table wider than a phone; a space between
    // them is the gap, the same as between any two inline things.
    private static HTMLDivElement? ScopeChips(IReadOnlyList<LogScopeValue>? scopes) =>
        scopes is null || scopes.Count == 0
            ? null
            : Div.Class("flex flex-wrap gap-1")[
                scopes.Select(s => Ui.Badge.Sm.Key(s.Key).Class("max-w-full font-mono break-all whitespace-normal!")[$"{s.Key}={s.Value}"])
            ];

    private static UiBadge LevelBadge(LogLevel level) => Ui.Badge.Sm
        .Color(level switch
        {
            LogLevel.Critical or LogLevel.Error => Ui.Color.Red,
            LogLevel.Warning => Ui.Color.Yellow,
            LogLevel.Information => Ui.Color.Blue,
            _ => (Ui.Color?)null,
        })[level.ToString()];

    private void OnLogged(object? sender, EventArgs e)
    {
        // Only the live tail is push-driven. In History mode a render per log line would mean a database
        // query per log line — a self-inflicted storm exactly when the app is at its noisiest.
        if (!IsHistory)
        {
            StateHasChanged();
        }
    }

    private void Unsubscribe()
    {
        if (_subscribed)
        {
            buffer.Changed -= OnLogged;
            _subscribed = false;
        }
    }

    /// <summary>One row on screen, from either surface: keyed by the live tail's sequence number, or the stored entry's id.</summary>
    private sealed record LogRow(
        object Key,
        DateTimeOffset Timestamp,
        LogLevel Level,
        string Category,
        string Message,
        string? Exception,
        IReadOnlyList<LogScopeValue>? Scopes);
}
