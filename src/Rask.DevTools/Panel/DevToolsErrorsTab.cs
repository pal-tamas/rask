using System.Globalization;
using Rask.Core;
using Rask.DevTools.Probe;

namespace Rask.DevTools.Panel;

/// <summary>
///     The Errors tab: what went wrong while the page worked — its components' faults, with where on the page they
///     happened, and the framework's warnings and errors — newest first.
/// </summary>
/// <remarks>
///     Two logs feed it: the page's own, and the app-wide one every panel shares, for what the framework reported outside
///     any page's render or handler. A filter picks either or both.
/// </remarks>
internal sealed partial class DevToolsErrorsTab : Component
{
    /// <summary>How many errors the tab lists.</summary>
    internal const int RowLimit = 100;

    private const string All = "all";
    private const string Page = "page";
    private const string App = "app";

    private DevToolsErrorLog? _page;
    private DevToolsErrorLog? _app;
    private DevToolsRefreshGate? _gate;
    private string _filter = All;

    // The report open for editing, by row key, and what the developer has made of each draft so far.
    private string? _reporting;
    private readonly Dictionary<string, Draft> _drafts = new(StringComparer.Ordinal);

    /// <summary>The inspected page's errors.</summary>
    public required DevToolsErrorLog PageErrors { get; set; }

    /// <summary>The app-wide errors every panel shows.</summary>
    public required DevToolsErrorLog AppErrors { get; set; }

    /// <summary>Raised with a component's tree id when the developer asks to see it in the Tree tab.</summary>
    public Callback<long> OnShowInTree { get; set; }

    /// <summary>What a framework bug report says about where the app runs; without it, no error offers one.</summary>
    public DevToolsBugReport.Environment? ReportEnvironment { get; set; }

    // The filter is a field, which the render cache cannot see.
    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Task OnMount()
    {
        _gate = new DevToolsRefreshGate(StateHasChanged, CancellationToken);
        _page = PageErrors;
        _app = AppErrors;
        _page.Changed += OnChanged;
        _app.Changed += OnChanged;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task OnUnmount()
    {
        // Both logs outlive the panel; a handler left on either would keep this tab and its session alive.
        if (_page is { } page)
        {
            page.Changed -= OnChanged;
            _page = null;
        }

        if (_app is { } app)
        {
            app.Changed -= OnChanged;
            _app = null;
        }
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var errors = Merge(
            Showing(App) ? [] : PageErrors.Snapshot(),
            Showing(Page) ? [] : AppErrors.Snapshot());

        return Div.Class("flex flex-col gap-3")[
            Div.Class("flex flex-wrap items-center justify-between gap-2")[
                Ui.ButtonGroup[
                    FilterButton(All, "All"),
                    FilterButton(Page, "This page"),
                    FilterButton(App, "App-wide")
                ],
                Ui.Button.Outline.Sm.Title("Forget the errors listed").OnClick(Clear)["Clear"]
            ],
            errors.Count == 0
                ? DevToolsNothing.Title(NothingText)
                : Div.Class("flex flex-col gap-2")[
                    errors.Take(RowLimit).Select(Row).ToArray()
                ]
        ];
    }

    private void OnChanged(object? sender, EventArgs e) => _gate?.Notify();

    private void Clear()
    {
        if (!Showing(App))
        {
            PageErrors.Clear();
        }

        if (!Showing(Page))
        {
            AppErrors.Clear();
        }
    }

    private Component FilterButton(string id, string label) =>
        Ui.Button.Sm
            .Variant(Showing(id) ? null : Ui.ButtonVariant.Outline)
            .AriaPressed(Showing(id) ? AriaPressed.True : AriaPressed.False)
            .OnClick(() => _filter = id)[label];

    /// <summary>Both logs, newest first.</summary>
    internal static List<DevToolsError> Merge(DevToolsError[] page, DevToolsError[] app)
    {
        var merged = new List<DevToolsError>(page.Length + app.Length);
        merged.AddRange(page);
        merged.AddRange(app);
        merged.Sort(static (a, b) => b.At.CompareTo(a.At));
        return merged;
    }

    private bool Showing(string filter) => string.Equals(_filter, filter, StringComparison.Ordinal);

    private string NothingText =>
        Showing(App)
            ? "Nothing reported outside a page's work."
            : "No errors. A component that throws, and anything the framework warns about, is listed here.";

    private Component? ShowInTree(DevToolsError error) =>
        error.ComponentId is { } id && OnShowInTree.HasValue
            ? Ui.Button.Outline.Xs.OnClick(() => OnShowInTree.Invoke(id).AsTask())["Show in tree"]
            : null;

    private static string RowKey(DevToolsError error) =>
        (error.AppWide ? "app-" : "page-") + error.Sequence.ToString(CultureInfo.InvariantCulture);

    private Component Row(DevToolsError error) =>
        Ui.Card.Key(RowKey(error)).Sm[
            Ui.CardHeader[
                Ui.CardTitle.Class("flex flex-wrap items-center gap-2 text-sm")[
                    Ui.Badge.Variant(error.IsWarning ? Ui.BadgeVariant.Outline : Ui.BadgeVariant.Destructive)[KindLabel(error)],
                    Span.Class("font-mono break-all")[error.Title],
                    error.Count > 1 ? Ui.Badge.Secondary["×" + error.Count.ToString(CultureInfo.InvariantCulture)] : null,
                    error.AppWide ? Ui.Badge.Secondary["app-wide"] : null
                ],
                Ui.CardDescription.Class("text-xs")[
                    Span.Class("tabular-nums")[TimeZoneInfo.ConvertTime(error.At, Clock.Zone).ToString("HH:mm:ss", CultureInfo.InvariantCulture)],
                    CaughtLabel(error) is { } caught ? " · " + caught : null
                ]
            ],
            Ui.CardContent.Class("flex flex-col gap-2")[
                P.Class("whitespace-pre-wrap")[error.Message],
                error.Path.Count == 0
                    ? null
                    : Div.Class("flex flex-wrap items-center gap-2 text-xs")[
                        Span.Class("font-mono text-muted-foreground")[string.Join(" › ", error.Path)],
                        ShowInTree(error)
                    ],
                error.Detail is { } detail
                    ? Ui.Accordion[
                        Ui.AccordionItem.Value("stack")[
                            Ui.AccordionTrigger.Class("py-1")["Stack"],
                            Ui.AccordionContent[Pre.Class("rounded-md bg-muted p-2 text-xs break-all whitespace-pre-wrap")[detail]]
                        ]
                    ]
                    : null,
                error.LikelyFrameworkBug && ReportEnvironment is { } environment
                    ? Report(error, environment)
                    : null
            ]
        ];

    // An error whose stack points at Rask: a button, and once pressed, the report to review before GitHub sees any of it.
    private Component Report(DevToolsError error, DevToolsBugReport.Environment environment)
    {
        var key = RowKey(error);
        if (!string.Equals(_reporting, key, StringComparison.Ordinal))
        {
            return Div.Class("flex flex-wrap items-center gap-2 text-xs")[
                Span.Class("text-muted-foreground")["This looks like a bug in Rask itself."],
                Ui.Button.Outline.Xs.OnClick(() => _reporting = key)["Report framework bug"]
            ];
        }

        if (!_drafts.TryGetValue(key, out var draft))
        {
            var (title, body) = DevToolsBugReport.Draft(error, environment);
            draft = new Draft { Title = title, Body = body };
            _drafts[key] = draft;
        }

        return Div.Class("flex flex-col gap-2")[
            P.Class("text-xs text-muted-foreground")[
                "Check what it says and add what you can. Nothing leaves this machine until you submit the issue on GitHub; "
                + "the exception's message, props, data and file paths are not in it."
            ],
            Ui.Field[
                Ui.FieldLabel.For("report-title-" + key)["Title"],
                Ui.Input.Bind(() => draft.Title).Id("report-title-" + key).Live()
            ],
            Ui.Field[
                Ui.FieldLabel.For("report-issue-" + key)["Issue"],
                Ui.Textarea.Bind(() => draft.Body).Id("report-issue-" + key).Rows(12).Class("font-mono text-xs").Live()
            ],
            Div.Class("flex flex-wrap items-center gap-2")[
                Ui.Button.Sm
                    .Href(DevToolsBugReport.IssueUrl(draft.Title, draft.Body))
                    .Attributes(("target", "_blank"), ("rel", "noopener noreferrer"))["Open the issue on GitHub"],
                Ui.Button.Ghost.Sm.OnClick(() => _reporting = null)["Cancel"]
            ]
        ];
    }

    // Live, so the link to GitHub holds what has been typed when it is pressed.
    private sealed class Draft
    {
        public required string Title { get; set; }

        public required string Body { get; set; }
    }

    internal static string KindLabel(DevToolsError error) => error.Kind switch
    {
        DevToolsErrorKind.Render => "render",
        DevToolsErrorKind.Handler => "handler",
        DevToolsErrorKind.Lifecycle => "lifecycle",
        DevToolsErrorKind.Page => "page script",
        _ => error.IsWarning ? "warning" : "error",
    };

    // Whether a boundary took it, for the faults where that is a question: a render fault always ends at one, and a
    // diagnostic is not an exception anything could catch.
    private static string? CaughtLabel(DevToolsError error) => error.Kind switch
    {
        DevToolsErrorKind.Handler or DevToolsErrorKind.Lifecycle => error.Caught
            ? "caught by an error boundary"
            : "no error boundary caught it",
        _ => null,
    };
}
