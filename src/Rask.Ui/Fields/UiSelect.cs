namespace Rask;

/// <summary>shadcn's <c>Select</c>: one of a few. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
/// <remarks>
///     An enum or a code offers its own values. Other rows are handed to <c>Items</c>, or written: <c>Ui.SelectTrigger</c> with a <c>Ui.SelectValue</c>, and
///     <c>Ui.SelectContent</c> with a <c>Ui.SelectItem</c> for each. For rows of a table, found by typing, there is <c>Ui.Combobox</c>.
/// </remarks>
public sealed partial class UiSelect : Component, IFieldControl
{
    private readonly int _instance = InstanceNumbers.Next();
    private IOffered? _items;
    private IReadOnlyList<object?> _own = [];

    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Whether it can't be opened.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Whether it takes several answers. Bound to a member, a collection does.</summary>
    public bool? Multiple { get; set; }

    /// <summary>Its id.</summary>
    public string? Id { get; set; }

    /// <summary>Classes for its button.</summary>
    public string? Class { get; set; }

    /// <summary>The rows.</summary>
    /// <param name="rows">Each row's value and words.</param>
    /// <typeparam name="TKey">The type of a row's value.</typeparam>
    public UiSelect Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows) => Offer(UiCombobox.Held(rows));

    /// <summary>The values themselves.</summary>
    /// <param name="items">The values a pick writes.</param>
    /// <param name="text">What each is called; its own text when unset.</param>
    /// <typeparam name="TItem">The type of a value.</typeparam>
    public UiSelect Items<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text = null) => Offer(UiCombobox.Held(items, text));

    string IFieldControl.ControlId => "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind)
    {
        var bound = Ui.Select.Bind(bind).Placeholder(Placeholder).Disabled(Disabled).Id(Id).Class(Class).Offer(_items);
        return Children is { } written ? bound[written] : bound;
    }

    private UiSelect Offer(IOffered items)
    {
        _items = items;
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    private Task Keep(IReadOnlyList<object?> picked)
    {
        _own = picked;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var picker = Picker.Ask(new PickerAsk
        {
            ControlId = Id ?? "ui-select-" + _instance.ToString(CultureInfo.InvariantCulture), Items = _items, Current = () => _own, Commit = Keep, Many = Multiple == true,
            Locked = Disabled == true, Select = true, Placeholder = Placeholder, Look = Class,
        });
        return Children is { } written ? picker[written] : picker;
    }
}
