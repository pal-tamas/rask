using Rask.Core.Virtualization;

namespace Rask;

/// <summary>shadcn's <c>Combobox</c> over a member that holds a row's id.</summary>
/// <typeparam name="T">The member's type: the id, or the id or nothing.</typeparam>
[RaskChainEntry("UiCombobox")]
public sealed partial class UiBoundCombobox<T> : UiBound<T>
{
    private const int PageSize = 50;
    private const int RowHeight = 28;

    private readonly List<(object? Id, string Text, string? Detail)> _rows = [];
    private readonly VirtualScroll _scroll = new();
    private IOffered? _items;
    private string _typed = "";
    private int _total = -1;
    private int _asked;
    private (object? Id, string Text)? _held;

    /// <inheritdoc cref="UiCombobox.Placeholder" />
    public string? Placeholder { get; set; }

    /// <inheritdoc cref="UiCombobox.Items{TKey}(IChoiceSource{TKey})" />
    public UiBoundCombobox<T> Items<TKey>(IChoiceSource<TKey> source) => Offer(new Offered<TKey>(source));

    internal UiBoundCombobox<T> Offer(IOffered? items)
    {
        _items = items;
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    /// <inheritdoc />
    protected override Task OnMount() => Ask("", 0);

    private async Task Ask(string typed, int skip)
    {
        if (_items is null)
        {
            throw new InvalidOperationException("Ui.Combobox has no rows to pick from: write .Items(Company.Choices(c => c.Name)).");
        }

        var question = ++_asked;
        var (rows, total, held) = await _items.Page(typed, skip, PageSize, Current());
        if (question != _asked)
        {
            return; // an answer to words since typed over
        }

        if (skip == 0)
        {
            _rows.Clear();
        }

        _rows.AddRange(rows);
        (_typed, _total, _held) = (typed, total, held ?? _held);
    }

    private Task Scrolled(Rask.Core.Event e)
    {
        _scroll.Read(e);
        return _rows.Count < _total && _scroll.Window(RowHeight, 20, _rows.Count, 288).End >= _rows.Count ? Ask(_typed, _rows.Count) : Task.CompletedTask;
    }

    // What the words in the box say while nothing is typed is no search.
    private Task Typed(string typed) => Ask(_held is { } held && string.Equals(typed, held.Text, StringComparison.Ordinal) ? "" : typed, 0);

    // It closes over the id alone, so a press read off an older page still finds its row.
    private Func<Task> Picking(object? id) => () => Pick(id);

    private async Task Pick(object? id)
    {
        _held = (id, _rows.FirstOrDefault(row => Equals(row.Id, id)).Text ?? "");
        await Commit((T)id!);
        await Ask("", 0);
    }

    // An id the rows were asked for and none of them has.
    private string Missing(object? current) =>
        Bind is { } bind && _total >= 0 && current is not null && !TypedIds.IsUnset(current) ? DisplayNames.NoSuch(bind) : "";

    /// <inheritdoc />
    protected override Component? Render()
    {
        var current = (object?)Current();
        var list = ControlId + "-list";
        var says = _held is { } held && Equals(held.Id, current) ? held.Text : Missing(current);
        var locked = IsLocked;
        return Div.Data("rask-list", "strict").Class("ui-no-box")[
            Div.Class(UiLook.InputGroup, UiLook.ComboboxInput, Class).Role("group").Data(Pairs.Of(("slot", "input-group"), Pairs.When(locked, "disabled", "true"))).Style("anchor-name:--" + list)[
                Input.Value(says).Id(ControlId).Type(InputType.Text).Class(UiLook.Input, UiLook.InputGroupInput).Data(("slot", "input-group-control"), ("rask-unguarded", "")).Disabled(locked)
                    .Placeholder(Placeholder ?? RaskStrings.Get(RaskString.SelectChoose, "Choose...")).Role("combobox").Autocomplete("off")
                    .Aria(Pairs.With(Names(), ("haspopup", "listbox"), ("controls", list), ("expanded", "false"), ("autocomplete", "list"))).OnInput(Typed),
                Div.Class(UiLook.InputGroupAddon, "ui-input-group-addon-align-inline-end").Data(("slot", "input-group-addon"), ("align", "inline-end"))[
                    Ui.Button.Ghost.IconXs.Drawn("input-group-button", UiLook.InputGroupButton).TabIndex(-1).Disabled(locked).Asking(("popovertarget", list + "-popup"))
                        .Aria("hidden", "true")[Lucide.ChevronDown]
                ]
            ],
            Div.Id(list + "-popup").Popover(Rask.Core.Popover.Auto).TabIndex(-1).Class("ui-popup", UiLook.ComboboxContent, "ui-popup-list").Style(new PopupScope(list).Hangs("start"))
                .Data(Pairs.Of(("slot", "combobox-content"), ("open", ""), ("side", "bottom"), ("rask-place", "bottom start 4 0"), Pairs.When(_total == 0, "empty", "")))[
                Div.Class(UiLook.ComboboxEmpty).Data(("slot", "combobox-empty"), ("rask-list-empty", ""))[RaskStrings.Get(RaskString.SelectEmpty, "No results found")],
                Div.Id(list).Role("listbox").TabIndex(-1).Aria("labelledby", ControlId + "-label").Class(UiLook.ComboboxList).Data("slot", "combobox-list").OnScroll(Scrolled)[
                    _rows.Select((row, i) => Row.Of(list + "-" + i, row.Text, Equals(row.Id, current), UiLook.ComboboxItem, "combobox-item", Picking(row.Id))[
                        Row.Words(row.Text, row.Detail, Equals(row.Id, current), UiLook.ComboboxItemIndicator)])
                ]
            ]
        ];
    }
}
