using Rask.Core.Forms;
using Rask.Core.Routing;
using Rask.Data;
using Rask.SQLite.Browser;

namespace Rask.Site.DataDemo;

/// <summary>
///     Notes, in a database inside the tab: a form that saves one, a list that refreshes itself when it does, and a
///     search box whose matches come back ranked with the matched words marked.
/// </summary>
/// <remarks>
///     Nothing here loads data by hand. Both lists are queries over <see cref="Note" />, so a save of a note reads them
///     again, and the search follows the box.
/// </remarks>
[Route("/")]
public sealed partial class App(NotesReady ready, BrowserSqliteOwnership ownership) : Component
{
    // No Tailwind build here: the kit's sheet carries the components, and these few rules lay the page out
    // in Flux's colours (white on zinc-800 in the dark: #27272a).
    private const string Layout = """
        *,*::before,*::after{box-sizing:border-box}
        body{margin:0;background:#fff;color:#27272a;
          font:15px/1.5 system-ui,-apple-system,"Segoe UI",Roboto,sans-serif}
        .dark body{background:#27272a;color:#fff}
        h1,h2,p,ul{margin:0}
        .notes{max-width:44rem;margin:0 auto;padding:1rem;display:flex;flex-direction:column;gap:1.25rem}
        .notes-lede{opacity:.75;font-size:.875rem}
        .notes-form{display:flex;flex-direction:column;gap:.75rem}
        .notes-form>button{align-self:flex-start}
        .notes textarea{font:inherit}
        .notes h2{font-size:1rem;font-weight:600}
        .notes-list{padding:0;list-style:none}
        .notes-list>li{display:flex;flex-direction:column;gap:.125rem;padding:.625rem 0;
          border-bottom:1px solid color-mix(in oklab,currentColor 12%,transparent);overflow-wrap:anywhere}
        .notes-list>li:last-child{border-bottom:0}
        .note-body{opacity:.8;font-size:.875rem}
        .notes mark{background:color-mix(in oklab,#fbbf24 45%,transparent);color:inherit;border-radius:.2em}
        .notes-foot{opacity:.65;font-size:.75rem}
        """;

    private string _search = "";
    private bool? _owner;

    /// <inheritdoc />
    protected override Component? HeadAssets =>
    [
        Title["Notes in the browser — a Rask full-stack demo"],
        Meta.Charset("utf-8"),
        Meta.Name("viewport").Content("width=device-width, initial-scale=1"),
        Style[Raw.Value(UiStylesheet.Css)],
        Style[Raw.Value(Layout)],
    ];

    /// <inheritdoc />
    protected override async Task OnMount() => _owner = await ownership.Resolved.ConfigureAwait(false);

    // Every note, newest first: a save of a note reads it again.
    private Query<List<NoteRead>> Notes => Query(async () =>
    {
        await ready.Task.ConfigureAwait(false);
        return await Note.OrderByDescending(n => n.CreatedAt).Take(50).ConfigureAwait(false);
    });

    // The search: follows the box, and finds nothing while it is empty.
    private Query<List<Hit>> Hits => Query(async () =>
    {
        if (Term.Length == 0)
        {
            return [];
        }

        await ready.Task.ConfigureAwait(false);
        return await Note.Search(Term)
            .Take(20)
            .Select(n => new Hit(n.Id, FullText.Highlight(n.Title), FullText.Snippet(n.Body, 12)))
            .ConfigureAwait(false);
    });

    // The order the demo edits: a save of an order reads it again.
    private Query<List<OrderRead>> Orders => Query(async () =>
    {
        await ready.Task.ConfigureAwait(false);
        return await Order.OrderBy(o => o.CreatedAt).Take(1).ConfigureAwait(false);
    });

    private string Term => _search.Trim();

    /// <inheritdoc />
    protected override Component? Render()
    {
        var term = Term;
        var notes = Notes;

        return Main.Class("notes")[
            Div[
                Ui.Heading.Level(1).Lg["Notes"],
                P.Class("notes-lede")[
                    "A SQLite database inside this browser tab, written through EF Core and Rask.Data. "
                    + "Add a note, search for it, reload the page — it is still here."
                ]
            ],
            _owner == false
                ? Ui.Callout.Warning.Icon(Ui.IconName.ExclamationCircle).Id("not-owner").Role("alert")
                    .Heading("This demo is open in another tab, which owns its database.")
                    .Text("Close that tab and reload this one to see your notes.")
                : null,
            notes.Error is { } failed
                ? Ui.Callout.Danger.Icon(Ui.IconName.XCircle).Id("status").Role("alert")
                    .Heading("The database did not open: ").Text(failed.Message)
                : null,

            AddForm(),

            Ui.Input.Value(_search).Id("search").Label("Search notes").Icon(Ui.IconName.MagnifyingGlass)
                .Type(InputType.Search).Placeholder("Try “offline”, or a word from your note")
                .OnInput(v => _search = v ?? ""),

            term.Length > 0 ? Results(term, Hits) : Recent(notes),

            notes.Data is [var newest, ..] ? Rename(newest.Id) : null,
            notes.Data is [var first, ..] ? Checklist(first.Id) : null,
            Orders.Data is [var order] ? OrderLines(order) : null,

            Editor(),
            Ui.Confirm,

            P.Class("notes-foot")[
                "Nothing leaves your browser: the database is saved to IndexedDB every two seconds and restored "
                + "before the page reads it."
            ]
        ];
    }

    private static Component Recent(Query<List<NoteRead>> notes) =>
        Section.Aria("label", "Your notes")[
            H2["Your notes"],
            notes.Data is not { } rows
                ? Ui.Text.Role("status").Class("inline-flex items-center gap-2")[
                    Ui.Icon.Name(Ui.IconName.Loading).Variant(Ui.IconVariant.Mini), "Opening the database…"]
                : Ul.Id("notes").Class("notes-list")[rows.Select(n => Li.Key(n.Id).Class("note")[
                    Strong.Class("note-title")[n.Title],
                    Ui.Button.Ghost.Sm.Class("note-edit self-start")
                        .OnClick(() => Routes.App().Edit(n.Id).Go().Pushing())["Edit"],
                    n.Body is { Length: > 0 } body ? Span.Class("note-body")[body] : null
                ])]
        ];

    // A form straight over the aggregate's operation: its field is Rename's parameter, filled from the note, told what
    // Rename's Refuse and the note's [MaxLength] say as it is left — a field of Form.For commits as it is left — and
    // saved through Note.Rename(id, version, …).
    private static Component Rename(Guid newest) =>
        Section.Aria("label", "Rename the newest note")[
            H2["Rename the newest note"],
            Form.For(Note.Rename, newest)[f => [
                Ui.Field.Bind(() => f.Title).Label("New title"),
                Ui.Button.Id("rename-note").Type(Ui.ButtonType.Submit)["Rename"]
            ]]
        ];

    // A form over the generated Update, which takes the checklist as rows: an editable list, a row per item the note
    // holds, a blank item refused by NoteItem's Rules() under its own row (Items[1].Text). A row names its
    // item by Id: the Update writes it, adds a row with none, and lets go of an item no row names.
    private static Component Checklist(Guid newest) =>
        Section.Aria("label", "The newest note's checklist")[
            H2["The newest note's checklist"],
            Form.For(Note.Update, newest)[f => [
                Ui.Table.Id("checklist")[
                    Ui.TableColumns[Ui.TableColumn["Item"], Ui.TableColumn.End[""]],
                    Ui.TableRows[f.Items.Select((row, i) => Ui.TableRow.Key(i)[
                        Ui.TableCell[
                            Ui.Input.Bind(() => row.Text).Id($"item-{i}").Attributes(("aria-label", $"Item {i + 1}")),
                            Ui.Error.For(() => row.Text).Id($"item-{i}-error")
                        ],
                        Ui.TableCell.End[
                            Ui.Button.Ghost.Sm.Id($"remove-item-{i}").OnClick(() => f.Items.Remove(row))["Remove"]
                        ]
                    ])]
                ],
                Ui.Button.Id("add-item").OnClick(() => f.Items.Add(new()))["Add an item"],
                Ui.Button.Primary.Id("save-checklist").Type(Ui.ButtonType.Submit)["Save the checklist"]
            ]]
        ];

    // An order has a lifecycle, so it has verbs and no Update: AddLine, ChangeLine and RemoveLine write its lines, and any
    // other operation's form takes them as rows. On save the rows are set against the lines as they were opened — a new
    // row is AddLine, a changed one ChangeLine, a gone one RemoveLine — and all of it is saved with the customer, in one
    // transaction. A verb's refusal is told under its own row (Lines[1].Quantity); once shipped, every verb refuses.
    private static Component OrderLines(OrderRead order) =>
        Section.Aria("label", "An order")[
            H2["An order"],
            P.Id("order-status")[order.Status.ToString()],
            Form.For(Order.ChangeCustomer, order.Id)[f => [
                // What is refused about the whole order (shipped, or no line left) is said here, not as a toast.
                Validation.Summary.Template(entries => Ul.Id("order-refused")[
                    entries.Where(e => e.Field.Length == 0).Select(e => Li.Key(e.Message)[e.Message])]),
                Ui.Input.Bind(() => f.Customer).Id("order-customer").Label("Customer"),
                Ui.Table.Id("order-lines")[
                    Ui.TableColumns[Ui.TableColumn["Product"], Ui.TableColumn["Quantity"], Ui.TableColumn.End[""]],
                    Ui.TableRows[f.Lines.Select((row, i) => Ui.TableRow.Key(i)[
                        Ui.TableCell[
                            Ui.Input.Bind(() => row.Product).Id($"line-product-{i}").Disabled(row.Id is not null)
                                .Attributes(("aria-label", $"Product {i + 1}")),
                            Ui.Error.For(() => row.Product).Id($"line-product-{i}-error")
                        ],
                        Ui.TableCell[
                            Ui.Input.Bind(() => row.Quantity).Id($"line-quantity-{i}").Attributes(("aria-label", $"Quantity {i + 1}")),
                            Ui.Error.For(() => row.Quantity).Id($"line-quantity-{i}-error")
                        ],
                        Ui.TableCell.End[
                            Ui.Button.Ghost.Sm.Id($"remove-line-{i}").OnClick(() => f.Lines.Remove(row))["Remove"]
                        ]
                    ])]
                ],
                Ui.Button.Id("add-line").OnClick(() => f.Lines.Add(new()))["Add a line"],
                Ui.Button.Primary.Id("save-order").Type(Ui.ButtonType.Submit)["Save the order"]
            ]],
            Form.For(Order.Ship, order.Id)[_ => [
                Ui.Button.Id("ship-order").Type(Ui.ButtonType.Submit)["Ship"]
            ]]
        ];

    // A form over Note's factory: saved through Note.Create(title, body), which reads the two queries above again (they
    // read notes), and read afresh after the save, so its fields start over empty.
    private static OperationForm<NoteCreateInput> AddForm() =>
        Form.For(Note.Create).Class("notes-form")[f => [
            Ui.Input.Bind(() => f.Title).Id("note-title").Label("Title").MaxLength(120),
            Ui.Textarea.Bind(() => f.Body).Id("note-body").Label("Note").Rows(3),
            Ui.Button.Primary.Id("add-note").Type(Ui.ButtonType.Submit)["Add note"]
        ]];

    // A note's editor over the list, at /<id>/edit: Note's Rename, and Note's Delete, which its DeletionRules() may refuse.
    // Note's create takes a body its rename does not, so the editor is given the one form it draws; its heading is Note's
    // own name, "Edit note".
    private static UiAggregateEditor<Note, Guid, object> Editor() =>
        Note.Editor().Edit(id => Form.For(Note.Rename, id)[f => [
            Ui.Field.Bind(() => f.Title).Label("Title"),
            Ui.Button.Primary.Id("save-note").Type(Ui.ButtonType.Submit)["Save"]
        ]]);

    private static Component Results(string term, Query<List<Hit>> hits) =>
        Section.Aria("label", "Search results")[
            H2.Id("results-heading")[ResultsHeading(term, hits.IsPlaceholderData ? null : hits.Data)],
            hits is { IsPlaceholderData: false, Data.Count: 0 }
                ? P.Id("no-hits").Class("note-body")["Nothing matches every word. The last word also matches as a prefix."]
                : Ul.Id("hits").Class("notes-list")[(hits.Data ?? []).Select(h => Li.Key(h.Id).Class("hit")[
                    MarkedText.Text(h.Title ?? "").Class("hit-title"),
                    MarkedText.Text(h.Excerpt ?? "").Class("note-body")
                ])]
        ];

    private static string ResultsHeading(string term, List<Hit>? found) => found switch
    {
        null => $"Searching for “{term}”…",
        { Count: 1 } => $"1 match for “{term}”",
        _ => $"{found.Count} matches for “{term}”",
    };

    /// <summary>One search match: the title with its matched words marked, and the best passage of the body.</summary>
    public sealed record Hit(Guid Id, string? Title, string? Excerpt);
}
