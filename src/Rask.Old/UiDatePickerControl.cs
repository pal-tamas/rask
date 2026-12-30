using System.Globalization;
using System.Linq.Expressions;
using Rask.Core.Forms;

namespace Rask.Old;

/// <summary>
/// What every date picker takes — Flux UI's <c>flux:date-picker</c> props — whichever of the two it is:
/// <see cref="UiDatePicker" /> for a day, <see cref="UiDatePickerRange" /> for a range.
/// </summary>
/// <remarks>
/// <para>
/// <b>The mode is the step that opens it</b>, as for <see cref="UiCalendarControl{T}" />: <c>Ui.DatePicker</c> binds a
/// <c>DateOnly</c> and picks a day, <c>Ui.DatePicker.Range</c> binds a <see cref="UiDateRange" /> and picks a range.
/// </para>
/// <para>
/// A field that shows the choice and a calendar in a popup beside it. The popup is the platform's own — a
/// <c>popover</c>, so the browser owns the top layer, Escape, a click outside and handing focus back — and a
/// pick that finishes the choice closes it on the same click. A form control like the kit's inputs:
/// <see cref="Label" />, <see cref="Description" /> and validation work as they do there.
/// </para>
/// <para>
/// <b>On a phone</b> — under 640 px — it is what Flux's is there: the same popup centred over a dimmed page, one
/// month of larger days, and Cancel and a selecting button under them. A pick marks the day and writes nothing;
/// the button writes it, and Cancel, Escape and a press outside leave the value as it was. All of that is the
/// browser's, as it is Flux's script's (<c>rask-hooks/calendar.ts</c>): the page hears the value.
/// </para>
/// </remarks>
/// <typeparam name="T">What is chosen: a day or a range.</typeparam>
public abstract partial class UiDatePickerControl<T> : Component, IFormControl<T>, IUiFormControl, IUiClock, IDeferredBind, IUiLockable, IRelaysUnread
{
    private static readonly Dictionary<string, string?> Marks = new(StringComparer.Ordinal)
    {
        ["ui-control"] = "",
        ["ui-date-picker"] = "",
    };

    private static readonly Dictionary<string, string?> PopupMarks = new(StringComparer.Ordinal)
    {
        ["rask-lock"] = "",
        // Under the trigger's start, five pixels away: the runtime keeps it inside the viewport from this, and
        // leaves it to the stylesheet where that says so (the phone's sheet).
        ["rask-place"] = "bottom start 5 0",
    };

    private readonly string _popover = UiDatePickerIds.Next();
    private string? _ownId;

    // Where it says what it cannot take when it is a part of another control (IRelaysUnread), as last drawn.
    private Func<string, Task>? _relay;
    private (bool Held, T? Value, T? Given) _own;

    // The typed fields the reader emptied, a bit a slot: a range is nothing chosen once both are.
    private int _emptied;

    // What the last render resolved. The picker's handlers read it when they run and close over none of it: a
    // pick or a typed date sent from an older page reaches the handler that is the same as the one it was sent
    // to, and a handler made of one render's choice is a different one every render — so the last of a few
    // quick picks ran nothing.
    private Drawn? _drawn;

    /// <inheritdoc cref="IUiFormControl.Label" />
    public string? Label { get; set; }

    /// <inheritdoc cref="IUiFormControl.Description" />
    public string? Description { get; set; }

    /// <inheritdoc cref="IUiFormControl.DescriptionTrailing" />
    public string? DescriptionTrailing { get; set; }

    /// <inheritdoc cref="IUiFormControl.Badge" />
    public string? Badge { get; set; }

    /// <summary>
    ///     What opens the picker. Unset — and with no <see cref="Trigger" /> — it is typed: the day typed in the culture's
    ///     order and separators (hu 2026. 11. 06., en-US 11/06/2026), a range as its start and its end side by side, or
    ///     picked in a calendar whose header chooses the month and the year. <see cref="Ui.DatePickerType.Button" /> is
    ///     Flux's own default, a field-shaped button showing the choice; <see cref="Ui.DatePickerType.Input" /> is Flux's
    ///     <c>type="input"</c>, one field under the plain header.
    /// </summary>
    public Ui.DatePickerType? Type { get; set; }

    /// <summary>What the trigger shows while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <summary>The earliest selectable day; also where the "All Time" preset starts.</summary>
    public DateOnly? Min { get; set; }

    /// <summary>The latest selectable day.</summary>
    public DateOnly? Max { get; set; }

    /// <summary>Days that cannot be selected.</summary>
    public IReadOnlyCollection<DateOnly>? Unavailable { get; set; }

    /// <summary>The fewest days a range may hold.</summary>
    public int? MinRange { get; set; }

    /// <summary>The most days a range may hold.</summary>
    public int? MaxRange { get; set; }

    /// <summary>The day the calendar opens to while nothing is chosen.</summary>
    public DateOnly? OpenTo { get; set; }

    /// <summary>Opens to <see cref="OpenTo" /> whatever is chosen.</summary>
    public bool? ForceOpenTo { get; set; }

    /// <summary>
    ///     What is picked: a day or a range. The step that opens the picker says it
    ///     (<c>Ui.DatePicker.Range.Bind(…)</c>); set again on an opened picker it has to agree with what is bound.
    /// </summary>
    public Ui.DatePickerMode? Mode { get; set; }

    /// <summary>How many months are shown side by side: one, or two for a range, unless set.</summary>
    public int? Months { get; set; }

    /// <summary>How large the calendar's day cells are.</summary>
    public Ui.DatePickerSize? Size { get; set; }

    /// <summary>The day the week starts on. The locale's own unless set.</summary>
    public DayOfWeek? StartDay { get; set; }

    /// <summary>Shows each week's number.</summary>
    public bool? WeekNumbers { get; set; }

    /// <summary>Makes the month and the year in the header selects: so unless set, while the picker is typed (<see cref="Type" />).</summary>
    public bool? SelectableHeader { get; set; }

    /// <summary>Adds the shortcut that comes back to this month, and picks today once there.</summary>
    public bool? WithToday { get; set; }

    /// <summary>Always draws six weeks, so paging never changes the height.</summary>
    public bool? FixedWeeks { get; set; }

    /// <summary>
    ///     Inputs over the months to type the date into — a range's start and end — drawn as parts (custom) or as
    ///     the browser's date fields (native): <c>.WithInputs()</c>, <c>.WithInputs(Ui.DatePickerInputVariant.Native)</c>.
    /// </summary>
    public Ui.DatePickerInputVariant? WithInputs { get; set; }

    /// <summary>Holds the choice until the reader confirms it with the popup's button.</summary>
    public bool? WithConfirmation { get; set; }

    /// <summary>Lists preset ranges beside the calendar.</summary>
    public bool? WithPresets { get; set; }

    /// <summary>Which presets are listed, in this order. Setting it lists them.</summary>
    public IReadOnlyList<Ui.DateRangePreset>? Presets { get; set; }

    /// <summary>
    ///     A button that empties the picker, shown while a date is chosen. A bound <c>DateOnly?</c> or
    ///     <c>UiDateRange?</c> becomes <see langword="null" />; one that cannot be goes back to its unset value.
    /// </summary>
    public bool? Clearable { get; set; }

    /// <summary>Prevents the reader from opening the picker.</summary>
    public bool? Disabled { get; set; }

    /// <inheritdoc />
    bool ILockedControl.Locked => Disabled == true;

    /// <inheritdoc cref="IUiFormControl.Invalid" />
    public bool? Invalid { get; set; }

    /// <summary>The locale the names, the week and the shown date follow. The app's culture unless set.</summary>
    public string? Locale { get; set; }

    /// <summary>What opens the picker instead of its own trigger: <c>Ui.DatePickerInput</c>s, a <c>Ui.DatePickerButton</c>.</summary>
    public Component? Trigger { get; set; }

    /// <summary>Extra classes for the picker.</summary>
    public string? Class { get; set; }

    /// <summary>The trigger's id; derived from the binding or the label unless set.</summary>
    public string? Id { get; set; }

    /// <inheritdoc cref="IUiFormControl.ShowValidation" />
    public bool? ShowValidation { get; set; }

    /// <inheritdoc cref="IUiFormControl.AriaRequired" />
    public Fn<bool>? AriaRequired { get; set; }

    /// <inheritdoc />
    public T? Value { get; set; }

    /// <inheritdoc />
    public Callback<T> OnChange { get; set; }

    /// <inheritdoc />
    public Expression<Func<T>>? Bind { get; set; }

    /// <inheritdoc />
    public Validator<T>? Validate { get; set; }

    /// <inheritdoc />
    public Callback<T> AfterBind { get; set; }

    /// <summary>
    ///     Writes the model as soon as it is chosen, and validates then:
    ///     <c>Ui.DatePicker.Bind(() =&gt; m.From).Live()</c>. Flux's <c>wire:model.live</c>. Without it the choice is
    ///     written with the next action, and travels with that — Flux's <c>wire:model</c>.
    /// </summary>
    public bool? Live { get; set; }

    /// <inheritdoc />
    DateOnly? IUiClock.Today { get; set; }

    /// <inheritdoc />
    Func<string, Task>? IRelaysUnread.Relay => _relay;

    string IUiFieldControl.ControlId => Id is null && BoundMember is null && Label is null
        ? _ownId ??= FieldId.Own(InstanceNumbers.Next())
        : FieldId.Derive(this, Id, BoundMember, Label);

    LambdaExpression? IUiFieldControl.Bound => BoundMember;

    // Whether the control it is drawn as a part of is bound to a member that must be filled (UiRequiredPart).
    private bool _partOfRequired;

    bool IUiFieldControl.PartOfRequired => _partOfRequired;

    // A choice the picker keeps itself, and the typed fields emptied, are FIELDS, which the render cache cannot see.
    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private protected string PopoverId => _popover;

    /// <summary>Two months for a range, as Flux defaults.</summary>
    private protected virtual int DefaultMonths => 1;

    /// <summary>The mode this picker's bound type is.</summary>
    private protected abstract Ui.DatePickerMode Bound { get; }

    private protected abstract string DefaultPlaceholder { get; }

    /// <summary>The popup's confirming button: "Select date", or "Select dates" for a range.</summary>
    private protected abstract string ConfirmLabel { get; }

    private bool Confirms => WithConfirmation == true;

    /// <summary>How the picker reads and writes what it is bound to: its own <c>Bind</c> unless it says otherwise.</summary>
    private protected virtual UiPickerBinding<T> Binding => UiPickerBinding<T>.Own;

    // The member the picker is bound to — its Bind, or a member that holds the day as something else — for the field.
    private LambdaExpression? BoundMember => Binding.Bound(this);

    // Neither a Type nor a Trigger said: the day typed in the culture's order or picked in a calendar whose header
    // chooses the month and the year.
    private bool IsTyped => Type is null && Trigger is null;

    /// <summary>
    ///     The trigger drawn while nothing says which: the day typed into one field, the culture's order and
    ///     separators.
    /// </summary>
    private protected virtual Component TypedTrigger() => Ui.DatePickerInput;

    /// <inheritdoc />
    protected override Component? Render()
    {
        _partOfRequired = UiRequiredPart.Around();
        var field = UiWithField.For(this);
        UiDatePickerModes.Check(Mode, Bound);
        _relay = UiUnreadRelay.Around();
        var (acc, ctx, bound) = Binding.Resolve(this);
        var committed = BoundMember is null && _own.Held && EqualityComparer<T?>.Default.Equals(Value, _own.Given) ? _own.Value : bound;
        var options = Options();

        Task Commit(T value)
        {
            // Locked, it keeps even its own choice: what it was sent was written by hand (#1272).
            if (ILockedControl.Refuses(this, acc))
            {
                return Task.CompletedTask;
            }

            _own = (BoundMember is null, value, Value);
            _emptied = 0;
            return Binding.CommitAsync(this, acc, ctx, value);
        }

        var scope = new UiDatePickerScope
        {
            PopoverId = PopoverId,
            CalendarId = PopoverId + "-calendar",
            ControlId = field.ControlId,
            Placeholder = Placeholder ?? DefaultPlaceholder,
            Culture = options.Culture,
            Text = Text(committed, options),
            Disabled = Disabled == true,
            Invalid = field.Invalid,
            Aria = field.Aria,
            Clearable = Clearable == true,
            Clear = ClearAsync,
            Dates = Dates(committed),
            Typed = (slot, date) => TypedAsync(slot, date, committed),
            Heard = HeardAsync,
            Untyped = (slot, half, fields) => UntypedAsync(slot, half, fields, acc, ctx, committed),
            FirstEdit = FormCommit.FirstEdit(acc, ctx),
            Waits = UiDraws.Waits(this, BoundMember is not null),
        };

        _drawn = new Drawn(Commit, scope, acc, ctx, options, committed);
        var picks = Picks(committed);
        var config = UiCalendarHook.Config(options, picks.Mode, new UiCalendarHook.Picker(Confirms, scope.Placeholder));

        return field.Wrap(
            // The popup hangs under the whole picker — under both fields of a range typed into two. Whether it is
            // open, and what is picked in it, are the browser's (rask-hooks/calendar.ts); the page hears the choice.
            Div.Class(UiPickerWidth.For(Class), Class)
                .Data(Hooked(config))
                .Attributes(("style", "anchor-name:--" + PopoverId))[
                Field(committed),
                Context.Provide(scope)[Trigger ?? OwnTrigger()],
                Popup(Calendar(scope.CalendarId, options, picks, committed))
            ]);
    }

    private Dictionary<string, string?> Hooked(string config) => new(Marks, StringComparer.Ordinal)
    {
        ["rask-calendar"] = config,
        ["rask-open-mark"] = PopoverId,
    };

    // The one field the page hears the choice through, first in the picker: on change, or as it is chosen for a
    // bound picker that says `.Live()`; bound and waiting, it goes ahead of the reader's next action. A picker
    // that keeps its own choice hears nothing.
    private HTMLInputElement<string> Field(T? committed)
    {
        var field = Input.Value(Written(committed)).Type(InputType.Hidden);
        if (BoundMember is null && !OnChange.HasValue)
        {
            return field;
        }

        if (BoundMember is not null && Live == true)
        {
            return field.OnInput(ChangedAsync);
        }

        field = field.OnChange(ChangedAsync);
        return UiDraws.Waits(this, BoundMember is not null) ? field.Attributes(UiRuntimeMarks.WaitsForAction) : field;
    }

    // A typed field left with no date in it. Half filled is no date at all; emptied is nothing chosen — once
    // every field of the trigger is, since a range with one end is no range either.
    private Task UntypedAsync(
        int slot, bool half, int fields, ExpressionAccessor.Accessor? accessor, EditContext? context, T? committed)
    {
        if (ILockedControl.Refuses(this, accessor))
        {
            return Task.CompletedTask;
        }

        var every = (1 << fields) - 1;
        _emptied = half ? _emptied & ~(1 << slot) : _emptied | (1 << slot);
        if (half || (_emptied & every) != every)
        {
            return Binding.UnreadAsync(this, accessor, context, committed, UnreadValue.Say(RaskString.ValidationDate));
        }

        return EmptyAsync(accessor, context);
    }

    private Drawn Latest => _drawn ?? throw new InvalidOperationException("The date picker has not been drawn.");

    // What the calendar announced: only a choice it could have drawn, of days the reader can press (#1272).
    private Task ChangedAsync(string text)
    {
        if (!TryRead(text, out var value))
        {
            return Task.CompletedTask;
        }

        var drawn = Latest;
        var picks = Picks(value);
        if (!picks.DrawnBy(drawn.Options))
        {
            UiRefusals.Unoffered(this, drawn.Accessor);
            return Task.CompletedTask;
        }

        // A range typed into the calendar's own inputs is not held to its length there: here it is, and said (#1273).
        return picks.LengthRefusal(drawn.Options) is { } said
            ? Binding.UnreadAsync(this, drawn.Accessor, drawn.Context, drawn.Committed, said)
            : drawn.Commit(value);
    }

    // A date typed into one of the trigger's fields: taken within the limits; outside them it is not, and the field
    // says why under it (#1273) — the reader typed it, so it is no refusal to log.
    private Task TypedAsync(int slot, DateOnly date, T? committed)
    {
        var drawn = Latest;
        var value = Typed(committed, slot, date);
        return Picks(value).Refusal(drawn.Options) is { } said
            ? Binding.UnreadAsync(this, drawn.Accessor, drawn.Context, committed, said)
            : drawn.Commit(value);
    }

    // A typed field's date, read against the fields as last drawn.
    private Task HeardAsync(int slot, string text) => UiDatePickerInput.Hear(Latest.Scope, slot, text);

    // The clear button's: every typed field counts as emptied, and a choice still waiting to be confirmed goes
    // with the one that was written.
    private Task ClearAsync()
    {
        _emptied = ~0;
        return EmptyAsync(Latest.Accessor, Latest.Context);
    }

    // Nothing chosen, however the reader said so — the clear button, or every part of every field erased: null
    // where the bound member can say so, the type's unset value where it cannot.
    private Task EmptyAsync(ExpressionAccessor.Accessor? accessor, EditContext? context)
    {
        if (ILockedControl.Refuses(this, accessor))
        {
            return Task.CompletedTask;
        }

        _own = (BoundMember is null, default, Value);
        return Binding.ClearAsync(this, accessor, context);
    }

    /// <summary>What "chosen" means for this picker, over the value as it stands.</summary>
    private protected abstract UiCalendarPicks Picks(T? current);

    /// <summary>The value as the picker's field carries it (<see cref="UiCalendarValue" />).</summary>
    private protected abstract string Written(T? value);

    /// <summary>Reads what the browser announced; false for text that is no value of this picker.</summary>
    private protected abstract bool TryRead(string text, out T value);

    /// <summary>What the button shows for <paramref name="current" />; nothing while it is unset.</summary>
    private protected abstract string? Text(T? current, UiCalendarOptions options);

    /// <summary>The day each typed field holds: one, or a range's start and end.</summary>
    private protected abstract IReadOnlyList<DateOnly?> Dates(T? current);

    /// <summary>The value with <paramref name="date" /> typed into field <paramref name="slot" />.</summary>
    private protected abstract T Typed(T? current, int slot, DateOnly date);

    /// <summary>What stands before the months: a range picker's preset list.</summary>
    private protected virtual Component? Aside(T? current, UiCalendarOptions options) => null;

    /// <summary>What stands under the months, over the buttons: a range picker's presets as a phone lists them.</summary>
    private protected virtual Component? Below(T? current, UiCalendarOptions options) => null;

    // The months in the popup, a range's presets before them and the confirming buttons under them.
    private Component Calendar(string id, UiCalendarOptions options, UiCalendarPicks picks, T? current) =>
        UiCalendarGrid.Render(
            options with { Id = id, InPopup = true },
            picks,
            UiDatePickerLook.Calendar,
            Aside(current, options) ?? Div.Class(UiDatePickerLook.Aside),
            Fragment[Below(current, options), Footer()],
            marked: false);

    // Typed unless it says which: Flux's button and Flux's input are each a Type away.
    private Component OwnTrigger() => Type switch
    {
        Ui.DatePickerType.Button => Ui.DatePickerButton,
        Ui.DatePickerType.Input => Ui.DatePickerInput,
        _ => TypedTrigger(),
    };

    private Component Popup(Component calendar) =>
        Dialog
            .Id(PopoverId)
            .Class(UiDatePickerLook.Dialog)
            .Popover(Rask.Core.Popover.Auto)
            // The runtime holds the page still behind it while it is open, as Flux does: no scroll, no pointer.
            .Data(PopupMarks)
            .Attributes(("style", "position-anchor:--" + PopoverId))[
            UiPickerFocusPlaceholder.Render(),
            calendar
        ];

    // Flux's two buttons, there in every picker and shown where a choice waits to be confirmed. The confirming
    // press is heard on the box around the button, where Flux hears it too: both close the popup themselves.
    private Component Footer() =>
        Div.Class(Confirms ? UiDatePickerLook.Footer : UiDatePickerLook.FooterPhone)[
            Div.Class(UiDatePickerLook.FooterButton)[
                Ui.Button.Ghost.CommandFor(PopoverId).Command("hide-popover")[RaskStrings.Get(RaskString.DatePickerCancel, "Cancel")]
            ],
            Div.Class(UiDatePickerLook.FooterButton).Role("button").TabIndex(0).Attributes(UiCalendarHook.Named("confirm"))[
                Ui.Button.Primary.CommandFor(PopoverId).Command("hide-popover")[ConfirmLabel]
            ]
        ];

    private UiCalendarOptions Options()
    {
        var culture = Locale is { } locale ? CultureInfo.GetCultureInfo(locale) : CultureInfo.CurrentCulture;

        return new UiCalendarOptions(
            ((IUiClock)this).Today ?? UiCalendarOptions.Now(),
            culture,
            StartDay ?? culture.DateTimeFormat.FirstDayOfWeek,
            UiDatePickerLook.Cells(Size),
            Math.Max(1, Months ?? DefaultMonths))
        {
            Min = Min ?? Binding.Bounds.Min,
            Max = Max ?? Binding.Bounds.Max,
            Unavailable = Unavailable,
            MinRange = MinRange,
            MaxRange = MaxRange,
            OpenTo = OpenTo,
            ForceOpenTo = ForceOpenTo == true,
            WeekNumbers = WeekNumbers == true,
            SelectableHeader = SelectableHeader ?? IsTyped,
            WithInputs = WithInputs,
            WithToday = WithToday == true,
            FixedWeeks = FixedWeeks == true,
        };
    }

    private sealed record Drawn(
        Func<T, Task> Commit, UiDatePickerScope Scope, ExpressionAccessor.Accessor? Accessor, EditContext? Context, UiCalendarOptions Options, T? Committed);
}
