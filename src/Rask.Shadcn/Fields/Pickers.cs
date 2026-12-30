using Rask.Core.Virtualization;

namespace Rask.Shadcn;

/// <summary>shadcn's <c>Select</c>: one of a few. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
public sealed partial class UiSelect : Component, IFieldControl
{
    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Whether it can't be opened.</summary>
    public bool? Disabled { get; set; }

    string IFieldControl.ControlId => "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Ui.Select.Bind(bind).Placeholder(Placeholder).Disabled(Disabled);
}

/// <summary>shadcn's <c>Select</c> over a member: an enum or a code offers its own values.</summary>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiSelect")]
public sealed partial class UiBoundSelect<T> : UiBound<T>
{
    /// <inheritdoc cref="UiSelect.Placeholder" />
    public string? Placeholder { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var options = (Bind is { } bind ? RaskValidation.ShapeOf(ExpressionAccessor.Parse(bind))?.Options : null) ?? EnumOptions.Of(Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
        var held = Current();
        var list = ControlId + "-list";
        var chosen = options.FirstOrDefault(o => Equals(o.Value, held));
        return Div.Data("rask-list", "").Class("contents")[
            Button.Id(ControlId).Type(Rask.Core.ButtonType.Button).Role("combobox").Disabled(IsLocked).Class(Look.SelectTrigger, "w-full", Class)
                .Style("anchor-name:--" + list).Aria(Pairs.With(Names(), ("haspopup", "listbox"), ("controls", list), ("expanded", "false")))
                .Data(Pairs.Of(("slot", "select-trigger"), ("size", "default"), Pairs.When(chosen is null, "placeholder", "")))
                .Attributes(("popovertarget", list))[
                Span.Class(Look.SelectValue).Data("slot", "select-value")[chosen?.Label ?? Placeholder ?? RaskStrings.Get(RaskString.SelectChoose, "Choose...")],
                Lucide.ChevronDown.Class(Look.SelectTriggerIcon)
            ],
            Div.Id(list).Popover(Rask.Core.Popover.Auto).Role("listbox").TabIndex(-1).Class("ui-popup", Look.SelectContent, "ui-popup-list").Style(new PopupScope(list).Hangs("start"))
                .Data(("slot", "select-content"), ("open", ""), ("side", "bottom"), ("rask-place", "bottom start 4 0"), ("rask-lock", ""))[
                options.Select((option, i) => Row.Of(list + "-" + i, option.Label, ReferenceEquals(option, chosen), Look.SelectItem, "select-item", () => Commit((T)option.Value))[
                    Row.Words(option.Label, null, ReferenceEquals(option, chosen), Look.SelectItemIndicator)])
            ]
        ];
    }
}

internal static class Row
{
    internal static HTMLDivElement Of(string id, string key, bool picked, string look, string slot, Func<Task> pick) =>
        Markup.Div.Key(key).Id(id).Role("option").Class(look).Aria("selected", picked ? "true" : "false")
            .Data(Pairs.Of(("slot", slot), ("rask-list-text", key), Pairs.When(picked, "selected", "true"))).OnClick(pick);

    internal static Component Words(string text, string? detail, bool picked, string mark) =>
        Markup.Fragment[
            Markup.Span.Class("ui-row")[text, detail is null ? null : Markup.Span.Class("ui-row-detail")[detail]],
            picked ? Markup.Span.Class(mark)[Lucide.Check] : null
        ];
}

/// <summary>Rows a combobox offers, whatever the member they end in.</summary>
internal interface IOffered
{
    Task<(IReadOnlyList<(object? Id, string Text, string? Detail)> Rows, int Total, (object? Id, string Text)? Held)> Page(string typed, int skip, int take, object? held);
}

internal sealed record Offered<TKey>(IChoiceSource<TKey> Source) : IOffered
{
    public async Task<(IReadOnlyList<(object? Id, string Text, string? Detail)> Rows, int Total, (object? Id, string Text)? Held)> Page(string typed, int skip, int take, object? held)
    {
        var page = await Source.Page(typed, skip, take, held is TKey id ? [id] : null).ConfigureAwait(false);
        return ([.. page.Rows.Select(static r => ((object?)r.Id, r.Text, r.Detail))], page.Total, page.Picked is [var first, ..] ? (first.Id, first.Text) : null);
    }
}

/// <summary>shadcn's <c>Combobox</c>: one row of many, found by typing. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
public sealed partial class UiCombobox : Component, IFieldControl
{
    private IOffered? _items;

    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Whether it can't be opened.</summary>
    public bool? Disabled { get; set; }

    /// <summary>The rows, searched and paged where they are kept: <c>Company.Choices(c =&gt; c.Name)</c>.</summary>
    /// <param name="source">Where the rows come from.</param>
    /// <typeparam name="TKey">The type of a row's id.</typeparam>
    public UiCombobox Items<TKey>(IChoiceSource<TKey> source)
    {
        _items = new Offered<TKey>(source);
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    string IFieldControl.ControlId => "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind) => Ui.Combobox.Bind(bind).Placeholder(Placeholder).Disabled(Disabled).Offer(_items);
}

/// <summary>The one step of a combobox no property can hold: rows of any id's type.</summary>
public readonly partial struct RaskSeed_UiCombobox
{
    /// <inheritdoc cref="UiCombobox.Items{TKey}(IChoiceSource{TKey})" />
    public UiCombobox Items<TKey>(IChoiceSource<TKey> source) => ((UiCombobox)this).Items(source);
}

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
        var (rows, total, held) = await _items.Page(typed, skip, PageSize, Current()).ConfigureAwait(false);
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
    private Task Typed(string typed) => Ask(_held is { } held && typed == held.Text ? "" : typed, 0);

    // It closes over the id alone, so a press read off an older page still finds its row.
    private Func<Task> Picking(object? id) => () => Pick(id);

    private async Task Pick(object? id)
    {
        _held = (id, _rows.FirstOrDefault(row => Equals(row.Id, id)).Text ?? "");
        await Commit((T)id!).ConfigureAwait(false);
        await Ask("", 0).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var current = (object?)Current();
        var list = ControlId + "-list";
        var says = current is null || Equals(current, default(T)) && _held?.Id is null ? "" : _held is { } held && Equals(held.Id, current) ? held.Text : "";
        var locked = IsLocked;
        return Div.Data("rask-list", "strict").Class("contents")[
            Div.Class(Look.InputGroup, Look.ComboboxInput, Class).Role("group").Data(Pairs.Of(("slot", "input-group"), Pairs.When(locked, "disabled", "true"))).Style("anchor-name:--" + list)[
                Input.Value(says).Id(ControlId).Type(InputType.Text).Class(Look.Input, Look.InputGroupInput).Data(("slot", "input-group-control"), ("rask-unguarded", "")).Disabled(locked)
                    .Placeholder(Placeholder ?? RaskStrings.Get(RaskString.SelectChoose, "Choose...")).Role("combobox").Autocomplete("off")
                    .Aria(Pairs.With(Names(), ("haspopup", "listbox"), ("controls", list), ("expanded", "false"), ("autocomplete", "list"))).OnInput(Typed),
                Div.Class(Look.InputGroupAddon, "ui-input-group-addon-align-inline-end").Data(("slot", "input-group-addon"), ("align", "inline-end"))[
                    Ui.Button.Ghost.IconXs.Drawn("input-group-button", Look.InputGroupButton).TabIndex(-1).Disabled(locked).Asking(("popovertarget", list + "-popup"))
                        .Aria("hidden", "true")[Lucide.ChevronDown]
                ]
            ],
            Div.Id(list + "-popup").Popover(Rask.Core.Popover.Auto).TabIndex(-1).Class("ui-popup", Look.ComboboxContent, "ui-popup-list").Style(new PopupScope(list).Hangs("start"))
                .Data(Pairs.Of(("slot", "combobox-content"), ("open", ""), ("side", "bottom"), ("rask-place", "bottom start 4 0"), Pairs.When(_total == 0, "empty", "")))[
                Div.Class(Look.ComboboxEmpty).Data(("slot", "combobox-empty"), ("rask-list-empty", ""))[RaskStrings.Get(RaskString.SelectEmpty, "No results found")],
                Div.Id(list).Role("listbox").TabIndex(-1).Aria("labelledby", ControlId + "-label").Class(Look.ComboboxList).Data("slot", "combobox-list").OnScroll(Scrolled)[
                    _rows.Select((row, i) => Row.Of(list + "-" + i, row.Text, Equals(row.Id, current), Look.ComboboxItem, "combobox-item", Picking(row.Id))[
                        Row.Words(row.Text, row.Detail, Equals(row.Id, current), Look.ComboboxItemIndicator)])
                ]
            ]
        ];
    }
}
