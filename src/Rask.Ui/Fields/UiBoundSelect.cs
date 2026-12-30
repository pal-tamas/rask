namespace Rask;

/// <summary>shadcn's <c>Select</c> over a member: an enum or a code offers its own values.</summary>
/// <remarks>A member that may be left empty has a first item that chooses nothing.</remarks>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiSelect")]
public sealed partial class UiBoundSelect<T> : UiBound<T>, ILockedControl
{
    private readonly int _instance = InstanceNumbers.Next();
    private EditContext? _form;
    private IOffered? _items;
    private (T? Value, bool Kept) _own;

    /// <inheritdoc cref="UiSelect.Placeholder" />
    public string? Placeholder { get; set; }

    bool ILockedControl.Locked => IsLocked;

    string INamesDrawnControls.Called => "Ui.Select";

    string? INamesDrawnControls.PostsUnder => Bind is { } bound ? ExpressionAccessor.Parse(bound).PropertyName : null;

    private static bool Several { get; } = Answers.Several(typeof(T));

    /// <inheritdoc cref="UiSelect.Items{TKey}(IEnumerable{ChoiceRow{TKey}})" />
    public UiBoundSelect<T> Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows) => Offer(UiCombobox.Held(rows));

    /// <inheritdoc cref="UiSelect.Items{TItem}(IEnumerable{TItem}, Func{TItem, string}?)" />
    public UiBoundSelect<T> Items<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text = null) => Offer(UiCombobox.Held(items, text));

    internal UiBoundSelect<T> Offer(IOffered? items)
    {
        _items = items;
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    private string Prompt => Placeholder ?? RaskStrings.Get(RaskString.SelectChoose, "Choose...");

    // The rows handed over, or the member's own values; before them the one that chooses nothing, where nothing is an answer.
    private HeldRows<T> Rows()
    {
        var rows = _items?.Whole ?? [.. ((Bind is { } bind ? RaskValidation.ShapeOf(ExpressionAccessor.Parse(bind))?.Options : null)
            ?? EnumOptions.Of(Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T))).Select(static option => new PickRow(option.Value, option.Label))];
        return new HeldRows<T>(!Several && Answers.MayBeNone(typeof(T), Bind) ? [new PickRow(null, Prompt), .. rows] : rows);
    }

    private IReadOnlyList<object?> Current()
    {
        var (_, context, current) = FormCommit.Resolve(this);
        _form = context ?? _form;
        return Answers.In(_own.Kept ? _own.Value : current, Several);
    }

    private Task Write(IReadOnlyList<object?> picked)
    {
        var value = Several
            ? (T)(_items ?? throw new InvalidOperationException("A Ui.Select of several answers takes its rows from .Items(…).")).Collect(Bind is { } bind ? ExpressionAccessor.Parse(bind).PropertyType : typeof(T), picked)
            : picked is [{ } only, ..] ? (T)only : default!;
        if (Bind is null && !OnChange.HasValue)
        {
            _own = (value, true);
            return Task.CompletedTask;
        }

        var (accessor, context, _) = FormCommit.Resolve(this);
        return FormCommit.CommitAsync(this, accessor, context ?? _form, value);
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var picker = Picker.Ask(new PickerAsk
        {
            ControlId = Bind is null && Id is null ? "ui-select-" + _instance.ToString(CultureInfo.InvariantCulture) : ControlId,
            Items = Children is null || _items is not null ? Rows() : null, Current = Current, Commit = Write, Many = Several, Locked = IsLocked, Select = true,
            Placeholder = Prompt, Bound = Bind, Look = Class,
        });
        return Children is { } written ? picker[written] : picker;
    }
}
