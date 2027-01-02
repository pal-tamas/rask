namespace Rask;

/// <summary>
///     The list under a combobox and a select: which rows are on offer, which are drawn, what is chosen, and what a pick writes. Where the reader is
///     in it (the lit row, whether it is open, the rows a search leaves in a list held whole) is the browser's (<c>data-rask-list</c>, rask-list.ts).
/// </summary>
internal sealed partial class Picker : Component
{
    // The rows of the answers held, as they were last seen: a search that does not bring one leaves it named.
    private PickRow[] _faces = [];
    private PickerView? _view;
    private bool _written;

    /// <summary>What the control around it asks.</summary>
    public required PickerAsk Ask { get; set; }

    internal string ListId => Ask.ControlId + "-list";

    internal string PanelId => ListId + "-popup";

    /// <summary>Whether the list is typed into: a combobox is, a select is not.</summary>
    internal bool IsTyped => !Ask.Select;

    /// <summary>Whether what opens the list is a button, with the input inside it.</summary>
    internal bool HasButton { get; private set; }

    /// <summary>What it says while nothing is chosen. A part the page wrote says the page's words or none, as shadcn's.</summary>
    internal string? Waits => IsNameOnItsWay ? RaskStrings.Get(RaskString.SelectLoading, "Loading...") : Ask.Placeholder ?? Chooses;

    // An answer whose name is still on its way is no empty field.
    private bool IsNameOnItsWay => AwaitsFirstAnswer && Ask.Current().Any(IsSaid);

    private string? Chooses => _written ? null : RaskStrings.Get(RaskString.SelectChoose, "Choose...");

    /// <summary>The names assistive tech reads for what is not one of the browser's own controls.</summary>
    internal Dictionary<string, string?> Names(IReadOnlyDictionary<string, string?>? over)
    {
        var names = Pairs.Of(("haspopup", "listbox"), ("controls", ListId), ("expanded", "false"));
        if (FieldScope.For(Ask.ControlId) is { } scope)
        {
            names["labelledby"] = scope.ControlId + "-label";
            foreach (var (name, value) in new[] { ("describedby", scope.DescribedBy), ("invalid", scope.Invalid ? "true" : null), ("required", scope.Required ? "true" : null) })
            {
                if (value is not null)
                {
                    names[name] = value;
                }
            }
        }

        return Pairs.With(over, [.. Pairs.With(Ask.Names, [.. names.Select(static n => (n.Key, n.Value))]).Select(static n => (n.Key, n.Value))]);
    }

    /// <summary>What the call site says of the control in <c>data-*</c> and any other attribute, on the one that stands for it.</summary>
    internal T Marked<T>(T control)
        where T : Element
    {
        control = Kit.Given(control, Ask.Attributes);
        return Ask.Marks is null ? control : control.Data(Pairs.Over(Ask.Marks, control.Data));
    }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        AnswerStands();
        Component?[] written = [.. Children ?? []];
        _written = written.Length > 0;
        HasButton = written.Any(static c => c is UiComboboxTrigger);
        var view = _view = Read(written);

        return Div.Data(Pairs.Of(("rask-list", Kind()), Pairs.When(Ask.Own, "rask-list-own", view.Picked.Count > 0 ? Posted(view.Picked[0]) : ""))).Class("ui-no-box")[
            Context.Provide(new PickerScope(this, view))[written.Length > 0 ? written : Drawn()],
            SeekField(view),
            OpensField(),
            Ask.Many ? Drafts() : null,
            Ask.Posts is { } name && !Ask.Locked ? Fragment.Key("posts")[Posted(name, view)] : null
        ];
    }

    // What is drawn where no part is written.
    private Component?[] Drawn() => (Ask.Select, Ask.Many) switch
    {
        (true, _) => [Ui.SelectTrigger.Class("ui-select-whole", Ask.Look)[Ui.SelectValue], Ui.SelectContent],
        (_, true) => [Ui.ComboboxChips.Class(Ask.Look)[Ui.ComboboxValue, Ui.ComboboxChipsInput], Ui.ComboboxContent],
        _ => [Ui.ComboboxInput.ShowClear(Ask.Clears || _view?.Faces.Count > _faces.Length).Class(Ask.Look), Ui.ComboboxContent],
    };

    // What kind of list the browser keeps (rask-list.ts).
    private string Kind()
    {
        List<string> words = [];
        if (Ask.Select)
        {
            words.Add("ends");
        }
        else if (!Asks && !_windowed)
        {
            words.Add("filter");
        }

        if (Ask.Many)
        {
            words.Add("multiple");
            words.Add("top");
        }

        if (IsTyped && !HasButton)
        {
            words.Add(Ask.Many ? "clears" : "strict");
            words.Add("keeps");
        }

        if (!Ask.Own)
        {
            words.Add("sent");
        }

        return string.Join(' ', words);
    }

    // A field for each answer, as the browser's own select posts them: one of one answer posts nothing chosen as "".
    private IEnumerable<Component> Posted(string name, PickerView view) =>
        (Ask.Many || view.Picked.Count > 0 ? view.Picked : [null]).Select((value, at) =>
            Input.Key(at).Value(Posted(value)).Type(InputType.Hidden).Name(name));

    private static string Posted(object? value) => value is null ? string.Empty : Binding.FormatValue(value);

    // What the browser draws a pick with until the page has answered it: the tick of a row, and a chip with no words yet.
    private HTMLTemplateElement Drafts() =>
        (HTMLTemplateElement)Template.Data("rask-list-sent", "")[
            Ask.Select ? UiPickItem.Blank(Ui.SelectItem) : UiPickItem.Blank(Ui.ComboboxItem),
            Ask.Select ? null : Context.Provide(new PickerScope(this, _view!))[UiComboboxChip.Blank(Ui.ComboboxChip)]
        ];

    private PickerView Read(Component?[] written)
    {
        var picked = Ask.Current();
        var offered = Offered(written);
        DecideWindow(offered);
        var known = offered.Concat(_faces).Concat(_named).ToArray();
        _faces = [.. picked.Select(value => Array.Find(known, row => Equals(row.Value, value))).OfType<PickRow>()];

        // The chosen rows no answer brought stand first while nothing is typed. What is typed is answered with what it finds.
        IReadOnlyList<PickRow> rows = Asks && _question.Trim().Length == 0
            ? [.. _faces.Where(face => !offered.Any(row => Equals(row.Value, face.Value))), .. offered]
            : offered;
        var shown = Shown(rows);
        return new PickerView(shown, picked, Missing(offered, picked) is { Length: > 0 } missing ? [.. _faces, .. missing] : _faces, WindowOf(shown.Count), _found?.Length ?? 0);
    }

    // What is held, was asked for by its id and is no row: one the address named, of a row that is gone or not this reader's. It is said, and can be cleared.
    private PickRow[] Missing(IReadOnlyList<PickRow> offered, IReadOnlyList<object?> picked) =>
        Ask.Bound is not { } bound || Ask.Items is null || (Asks && _found is null) ? []
            : [.. picked.Where(value => IsSaid(value) && (Asks ? _askedFor.Contains(value) : !offered.Any(row => Equals(row.Value, value))) && !_faces.Any(face => Equals(face.Value, value)))
                .Select(value => new PickRow(value, DisplayNames.NoSuch(bound)))];

    // Zero, an empty text or an empty id is nothing chosen yet, not a row that is gone.
    private static bool IsSaid(object? value) => !TypedIds.IsUnset(value) && value switch
    {
        null or "" => false,
        Guid id => id != Guid.Empty,
        int or long or short or byte => Convert.ToInt64(value, CultureInfo.InvariantCulture) != 0,
        _ => true,
    };

    private IReadOnlyList<PickRow> Offered(Component?[] written) =>
        Asks ? _found ?? [] : Ask.Items?.Whole ?? [.. UiPickItem.In(written).Select(static item => item.AsRow())];

    // A handler closes over the value of its row and nothing else, so a press read off a page the rows have moved on since still means that row.
    private async Task Picked(object? value)
    {
        if (_view is not { } view || Ask.Locked || view.Rows.FirstOrDefault(row => Equals(row.Value, value)) is not { Off: false } row)
        {
            return;
        }

        var held = Ask.Current();
        if (!Ask.Many)
        {
            await Ask.Commit(value is null ? [] : [value]);
        }
        else
        {
            await Ask.Commit(held.Contains(value) ? [.. held.Where(answer => !Equals(answer, value))] : [.. held, value]);
        }

        if (!_faces.Contains(row))
        {
            _faces = [.. _faces, row];
        }
    }

    internal Func<Task> Picking(object? value) => () => Picked(value);

    internal Func<Task> Removing(object? value) => () => Ask.Locked ? Task.CompletedTask : Ask.Commit([.. Ask.Current().Where(answer => !Equals(answer, value))]);

    internal Task Clear() => Ask.Locked ? Task.CompletedTask : Ask.Commit([]);
}
