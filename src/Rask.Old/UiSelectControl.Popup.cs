using System.Globalization;

namespace Rask.Old;

// The open list: a native popover anchored to the trigger, holding the search field and the rows.
public abstract partial class UiSelectControl<T>
{
    private Component Popup(View view)
    {
        var popup = Div
            .Key("list")
            .Id(PanelId)
            .Popover(Popover.Auto)
            .Class(
                HasSearchField ? UiListboxLook.PopupOverList : UiListboxLook.Popup,
                HasSearchField ? UiListboxLook.Column : UiListboxLook.Scrolls,
                PillPopupLook(),
                OptionsClass)
            .Attributes(PopupMarks(view));

        return HasSearchField
            ? popup[SearchField(view), Scrolling(ListRole(Div.Id(ListId).Class(UiSelectLook.SearchedList, UiListboxLook.ListOverscroll, PillListLook())), view)[Rows(view)]]
            : Scrolling(ListRole(popup), view)[Rows(view)];
    }

    // The box that scrolls the rows: a windowed list hears where it is, and says how its rows are drawn (WindowMarks).
    private HTMLDivElement Scrolling(HTMLDivElement list, View view)
    {
        if (view.Window is null)
        {
            return list;
        }

        return HasSearchField ? list.OnScroll(Scrolled).Attributes(WindowMarks(view)) : list.OnScroll(Scrolled);
    }

    // On every list, one answer or several: Flux's listbox says so whatever it holds.
    private static HTMLDivElement ListRole(HTMLDivElement list) =>
        list.Role("listbox").TabIndex(-1).Aria("multiselectable", "true");

    // Opened and shut in the browser, by the trigger and the keys (rask-hooks/list.ts): the page says nothing of it,
    // and hears nothing.
    private Dictionary<string, string?> PopupMarks(View view)
    {
        var marks = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [Pills is null || HasSearchField ? "data-ui-options" : "data-ui-listbox-options"] = null,
            // While the list is open the page behind it neither scrolls nor takes the pointer, as on Flux.
            ["data-rask-lock"] = null,
            ["style"] = UiAnchor.Under(Prefixed, Position, Align),
            ["data-rask-place"] = UiAnchor.Place(Position, Align),
        };
        if (view.Window is not null && !HasSearchField)
        {
            // The popup is the list, and what scrolls it.
            foreach (var (name, value) in WindowMarks(view))
            {
                marks[name] = value;
            }
        }

        return marks;
    }

    // Every row the control writes is keyed — the options by their own key or their place, the rest by name — so
    // an option created while the list is open is a keyed change the live diff ships. Only a list that holds
    // something of the page's own (a separator) is still walked by position.
    private IEnumerable<Component?> Rows(View view)
    {
        if (Searches)
        {
            yield return EmptyRow(view);
        }

        // Written before the options, drawn before them: the pillbox's "Create new" that opens a form.
        if (view.Parts.Create is { } leading && view.Parts.CreateLeads)
        {
            yield return CreateRow(view, leading);
        }

        if (view.Window is { } window)
        {
            foreach (var row in WindowRows(view, window))
            {
                yield return row;
            }
        }

        foreach (var block in view.Window is null ? view.Parts.Blocks : [])
        {
            if (block.Other is { } other)
            {
                yield return other;
                continue;
            }

            if (block.Group is { } group && block.Rows.Count > 0)
            {
                yield return GroupHeading(group, block);
            }

            foreach (var row in block.Rows)
            {
                yield return OptionRow(view, row);
            }
        }

        if (view.Parts.Create is { } create && !view.Parts.CreateLeads)
        {
            yield return CreateRow(view, create);
        }
    }

    // A heading says how many rows it is over: the browser hides it with the last of them a search leaves out.
    private static Component GroupHeading(UiSelectGroup group, Block block) =>
        Div.Key("ui:group:" + block.Rows[0].Index.ToString(CultureInfo.InvariantCulture))
            .Class(UiListboxLook.GroupHeading)
            .Role("presentation")
            .Data("rask-list-group", block.Rows.Count.ToString(CultureInfo.InvariantCulture))[group.Label];

    // `at` is the row's place among the rows on offer, in a windowed list: it says how many there are and which it is, and
    // is as tall as every other — exactly, as the spacers count it: its height is fixed, its padding inside it, and every
    // line it draws kept to one (UiListWindow), the whole of it in its title.
    private Component OptionRow(View view, Row row, int at = -1)
    {
        var off = row.Option.Disabled == true;
        var picked = view.IsPicked(row);
        var windowed = at >= 0;
        var item = Div
            .Key(row.Option.Key ?? "ui:option:" + row.Index.ToString(CultureInfo.InvariantCulture))
            .Id(UiSelectNav.OptId(Prefixed, row.Index))
            .Style(windowed ? "height:" + view.RowHeight.ToString(CultureInfo.InvariantCulture) + "px" : null)
            .Title(windowed ? UiListWindow.TitleOf(row.Option) : null)
            .Role("option")
            .Class(RowLook(row.Option), row.Option.Class)
            .Aria(at < 0 ? UiOptionAria.For(off, picked) : UiOptionAria.For(off, picked, at + 1, SetSize(view)))
            .Attributes(Held ? OptionMarks(row.Option, picked) : UiDraws.With(OptionMarks(row.Option, picked), ("click", !off && CommitDraws)));

        // Held, the browser picks it (rask-hooks/lib/list-held.ts): the page hears the answer with the next action.
        return (off || Held ? item : Wired(item, row.Value))[
            RowContent(row.Option, windowed)
        ];
    }

    // A row's handler closes over its value and nothing else: not its place, which a search's answer or a new order
    // of the rows moves; not the row, whose option the page writes again in every render of its own; and not the
    // view (Latest). So a press read from a page the rows have moved on since finds the handler of the row that
    // holds that value now (Component.StaleEvents), wherever it is.
    private HTMLDivElement Wired(HTMLDivElement item, T value) => item.OnClick(() => PickedAsync(value));

    // The rest of a row's look, and a windowed row's fixed height, are the kit sheet's (ui.css, #1316).
    private string RowLook(UiSelectOption option)
    {
        if (Pills is not null)
        {
            return UiPillboxLook.Option;
        }

        return option.Description is null ? UiListboxLook.Option : UiListboxLook.OptionTallRow;
    }

    // What the browser reads a row by (rask-hooks/list.ts). Its words are its text unless the row draws more than
    // them — a description, an avatar's initials, content of the page's own — and then they are said.
    private Dictionary<string, string?> OptionMarks(UiSelectOption option, bool picked)
    {
        var marks = RowMarks(Pills is null ? "data-ui-option" : "data-ui-listbox-option", picked, hidden: false);
        if (option.Description is not null || option.Avatar is not null || option.HasCustomContent)
        {
            marks["data-rask-list-text"] = option.Text;
        }

        if (option.Keywords is { } keywords)
        {
            marks["data-rask-list-keywords"] = keywords;
        }

        if (option.Filterable == false)
        {
            marks["data-rask-list-keep"] = null;
        }

        if (IsCombobox && option.SelectedLabel is { } says)
        {
            marks["data-rask-list-says"] = says;
        }

        if (Held)
        {
            MarkHeld(marks, option);
        }

        return marks;
    }

    private static Dictionary<string, string?> RowMarks(string marker, bool picked, bool hidden)
    {
        var marks = new Dictionary<string, string?>(StringComparer.Ordinal) { [marker] = null };
        if (picked)
        {
            marks["data-selected"] = null;
        }

        if (hidden)
        {
            marks["data-hidden"] = null;
        }

        return marks;
    }

    // There all along and hidden while anything else is: the list never jumps a round trip behind the search.
    // Where the browser hides the rows it shows this one too, once a search has left none; what is rendered is
    // the list before anything is typed.
    private Component EmptyRow(View view)
    {
        var slot = view.Parts.Empty;
        var others = view.Found > 0 || (view.Parts.Create is not null && !HidesRows && view.CreateShown);
        var marks = RowMarks("data-ui-listbox-empty", picked: false, hidden: others);
        marks["data-rask-list-empty"] = null;

        // A list the page answers: the row says Flux's `when-loading` words instead while a field of the select waits on
        // the answer — the runtime marks it `data-loading` the moment the question leaves (rask-loading.ts).
        // Measured on fluxui.dev's backend search (2026-11-05): the rows drawn stay until the answer is here, the row only
        // shows, as ever, when no other does, and its words are its own text — so the loading ones are drawn over them
        // by CSS from `data-rask-list-loading`, and the row holds nothing more than Flux's.
        if (!HidesRows)
        {
            marks["data-rask-list-loading"] = Loading(slot);
        }

        return Div.Key("ui:empty").Class(UiListboxLook.Empty, HidesRows ? null : UiListboxLook.EmptyWhileAsked, slot?.Class).Attributes(marks)[
            Busy || AwaitsFirstAnswer ? [Loading(slot)] : slot?.Children ?? [Empty ?? RaskStrings.Get(RaskString.SelectEmpty, "No results found")]
        ];
    }

    // Nothing has been found yet, and nothing was looked for in vain either: the first answer is still on its way.
    private bool AwaitsFirstAnswer => _found is null && Volatile.Read(ref _unanswered) > 0;

    private static string Loading(UiSelectOptionEmpty? slot) =>
        slot?.WhenLoading ?? RaskStrings.Get(RaskString.SelectLoading, "Loading...");

    // Offered by the browser, at every key, once what is typed is long enough and names no option; a list with
    // nothing to type into always has it. A list the page filters is told by the page.
    private Component CreateRow(View view, UiSelectOptionCreate create)
    {
        var index = view.CreateIndex;
        var marks = RowMarks("data-ui-option-create", picked: false, hidden: Searches && (HidesRows || !view.CreateShown));
        marks["data-rask-list-create"] = Searches ? Math.Max(create.MinLength ?? 1, 1).ToString(CultureInfo.InvariantCulture) : string.Empty;
        // Pressed, it spins at once and takes no second press until its handler is done (rask-loading.ts), and the
        // list stays open meanwhile (rask-hooks/list.ts), as Flux's: one option made, however often it is pressed.
        marks["data-rask-loading"] = null;
        marks[UiSearchPause.LoadsAtOnce] = null;
        if (Busy)
        {
            marks["data-loading"] = "true";
        }

        return Div
            .Key("ui:create")
            .Id(UiSelectNav.OptId(Prefixed, index))
            .Class(UiListboxLook.Create, create.Class)
            .Attributes(marks)
            // The press runs the page's own code.
            .OnClick(CreateAsync)[
            Div.Class(UiListboxLook.CreateLead)[Ui.Icon.Name(Ui.IconName.Plus).Mini],
            Span.Class(Pills is null ? UiListboxLook.CreateWords : null)[create.Children ?? []],
            Ui.Icon.Name(Ui.IconName.Loading).Class(UiListboxLook.CreateBusy)
        ];
    }

    // ----- The search field over a listbox -------------------------------------------------------------

    private Component SearchField(View view)
    {
        var slot = view.Parts.Search;
        var aria = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (Pills is not null)
        {
            // The pillbox's search field names its list; the select's does not.
            aria["autocomplete"] = "list";
            aria["controls"] = ListId;
        }

        var marks = HearingMarks(Pills is null ? UiSelectLook.SearchMarks : UiPillboxLook.InputMarks(null), view.Parts.Create is not null);

        return Div.Class(UiSelectLook.Search, slot?.Class).Data(Pills is null ? "ui-select-search" : "ui-pillbox-search", "")[
            Div.Class(UiSelectLook.SearchIcon)[Ui.Icon.Name(slot?.Icon ?? Ui.IconName.MagnifyingGlass).Micro],
            Input
                // Only what the page itself holds: what is typed is the reader's, and a render says nothing of it.
                .Value(slot?.Value ?? string.Empty)
                .Id(SearchId)
                .Type(InputType.Text)
                // A space when there is none of its own: the clear button reads :placeholder-shown.
                .Placeholder(slot?.Placeholder ?? RaskStrings.Get(RaskString.SelectSearchPlaceholder, "Search..."))
                .Role("combobox")
                .Autocomplete("off")
                .Autofocus()
                .Attributes(marks)
                // The list's keys are the field's while it is typed into: Enter picks instead of submitting a
                // form around the select, and the arrows walk the rows instead of the caret.
                .Data("rask-contain-keys", UiListboxLook.ListKeys)
                .Class(UiSelectLook.SearchInput)
                .Aria(aria),
            slot?.Clearable == false ? null : Div.Class(UiSelectLook.SearchClear)[SearchClear()]
        ];
    }

    // Emptied in the browser (`data-rask-clear`), which tells the list — and the page, where it asked to hear
    // every key. A page that waits for a pause is told by the press itself: clearing is no typing to wait out.
    private Component SearchClear()
    {
        var button = Button
            .Type(ButtonType.Button)
            .TabIndex(-1)
            .Class(UiSelectLook.SearchClearButton)
            .Aria("label", RaskStrings.Get(RaskString.SelectSearchClear, "Clear command input"))
            .Attributes(("data-ui-button", null), ("data-rask-clear", SearchId));

        return (_pause > 0 ? button.OnClick(() => HearAsync(string.Empty)) : button)[
            Ui.Icon.Name(Ui.IconName.XMark).Micro
        ];
    }
}
