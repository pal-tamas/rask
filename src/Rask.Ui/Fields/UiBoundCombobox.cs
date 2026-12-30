using Rask.Core.Virtualization;

namespace Rask;

/// <summary>shadcn's <c>Combobox</c> over a member that holds a row's id, or several.</summary>
/// <remarks>
///     A member that is a collection takes several answers, each a chip: <c>Ui.Combobox.Bind(() =&gt; r.Products).Items(Product.Choices(p =&gt; p.Name))</c>.
///     Rows of a read face are searched and paged where they are kept, and what is chosen stays named when no search brings its row, or its row was archived.
/// </remarks>
/// <typeparam name="T">The member's type: the id, the id or nothing, or a collection of ids.</typeparam>
[RaskChainEntry("UiCombobox")]
public sealed partial class UiBoundCombobox<T> : UiBound<T>, ILockedControl
{
    private readonly int _instance = InstanceNumbers.Next();
    private EditContext? _form;
    private IOffered? _items;
    private (T? Value, bool Kept) _own;

    /// <inheritdoc cref="UiCombobox.Placeholder" />
    public string? Placeholder { get; set; }

    /// <inheritdoc cref="UiCombobox.ShowClear" />
    public bool? ShowClear { get; set; }

    bool ILockedControl.Locked => IsLocked;

    string INamesDrawnControls.Called => "Ui.Combobox";

    string? INamesDrawnControls.PostsUnder => Bind is { } bound ? ExpressionAccessor.Parse(bound).PropertyName : null;

    private static bool Several { get; } = Answers.Several(typeof(T));

    /// <inheritdoc cref="UiCombobox.Items{TKey}(IChoiceSource{TKey})" />
    public UiBoundCombobox<T> Items<TKey>(IChoiceSource<TKey> source) => Offer(new AskedRows<TKey>(source));

    /// <inheritdoc cref="UiCombobox.Items{TKey}(IEnumerable{ChoiceRow{TKey}})" />
    public UiBoundCombobox<T> Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows) => Offer(UiCombobox.Held(rows));

    /// <inheritdoc cref="UiCombobox.Items{TItem}(IEnumerable{TItem}, Func{TItem, string}?)" />
    public UiBoundCombobox<T> Items<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text = null) => Offer(UiCombobox.Held(items, text));

    internal UiBoundCombobox<T> Offer(IOffered? items)
    {
        _items = items;
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    private string OwnId => Bind is null && Id is null ? "ui-combobox-" + _instance.ToString(CultureInfo.InvariantCulture) : ControlId;

    private IReadOnlyList<object?> Current()
    {
        var (_, context, current) = FormCommit.Resolve(this);
        _form = context ?? _form;
        return Answers.In(_own.Kept ? _own.Value : current, Several);
    }

    private Task Write(IReadOnlyList<object?> picked)
    {
        var value = Several
            ? (T)(_items ?? throw NoRows()).Collect(Bind is { } bind ? ExpressionAccessor.Parse(bind).PropertyType : typeof(T), picked)
            : picked is [{ } only, ..] ? (T)only : default!;
        if (Bind is null && !OnChange.HasValue)
        {
            _own = (value, true);
            return Task.CompletedTask;
        }

        var (accessor, context, _) = FormCommit.Resolve(this);
        return FormCommit.CommitAsync(this, accessor, context ?? _form, value);
    }

    private static InvalidOperationException NoRows() =>
        new("A Ui.Combobox of several answers takes its rows from .Items(…): .Items(Product.Choices(p => p.Name)), .Items(names).");

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (_items is null && (Children is null || Several))
        {
            throw Several ? NoRows() : new InvalidOperationException("Ui.Combobox has no rows to pick from: write .Items(Company.Choices(c => c.Name)), or its items inside.");
        }

        var picker = Picker.Ask(new PickerAsk
        {
            ControlId = OwnId, Items = _items, Current = Current, Commit = Write, Many = Several, Clears = ShowClear ?? Answers.MayBeNone(typeof(T), Bind), Locked = IsLocked,
            Placeholder = Placeholder, Bound = Bind, Look = Class,
        });
        return Children is { } written ? picker[written] : picker;
    }
}
