using Rask.Core.Virtualization;

namespace Rask;

/// <summary>shadcn's <c>Combobox</c>: one row of many, found by typing. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</summary>
/// <remarks>
///     Its rows are handed to <c>Items</c>, and its parts are drawn by itself. Written parts take their place: <c>Ui.ComboboxInput</c>,
///     <c>Ui.ComboboxContent</c> with <c>Ui.ComboboxEmpty</c> and <c>Ui.ComboboxList</c>, and in that a <c>Ui.ComboboxItem</c> for each row drawn otherwise than as words.
/// </remarks>
public sealed partial class UiCombobox : Component, IFieldControl
{
    private readonly int _instance = InstanceNumbers.Next();
    private IOffered? _items;
    private IReadOnlyList<object?> _own = [];

    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <summary>Whether it can't be opened.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Whether what is chosen can be cleared with a button. Unset, it can where the member may be left empty.</summary>
    public bool? ShowClear { get; set; }

    /// <summary>Whether it takes several answers. Bound to a member, a collection does.</summary>
    public bool? Multiple { get; set; }

    /// <summary>Its id.</summary>
    public string? Id { get; set; }

    /// <summary>Classes for its box.</summary>
    public string? Class { get; set; }

    /// <summary>The rows, searched and paged where they are kept: <c>Company.Choices(c =&gt; c.Name)</c>.</summary>
    /// <param name="source">Where the rows come from.</param>
    /// <typeparam name="TKey">The type of a row's id.</typeparam>
    public UiCombobox Items<TKey>(IChoiceSource<TKey> source) => Offer(new AskedRows<TKey>(source));

    /// <summary>The rows, all here: the browser narrows them as the reader types.</summary>
    /// <param name="rows">Each row's id and words.</param>
    /// <typeparam name="TKey">The type of a row's id.</typeparam>
    public UiCombobox Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows) => Offer(Held(rows));

    /// <summary>The values themselves, all here.</summary>
    /// <param name="items">The values a pick writes.</param>
    /// <param name="text">What each is called; its own text when unset.</param>
    /// <typeparam name="TItem">The type of a value.</typeparam>
    public UiCombobox Items<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text = null) => Offer(Held(items, text));

    string IFieldControl.ControlId => "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind)
    {
        var bound = Ui.Combobox.Bind(bind).Placeholder(Placeholder).Disabled(Disabled).ShowClear(ShowClear).Id(Id).Class(Class).Offer(_items);
        return Children is { } written ? bound[written] : bound;
    }

    internal static HeldRows<TKey> Held<TKey>(IEnumerable<ChoiceRow<TKey>> rows) => new([.. rows.Select(static row => new PickRow(row.Id, row.Text, row.Detail))]);

    internal static HeldRows<TItem> Held<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text) =>
        new([.. items.Select(item => new PickRow(item, text?.Invoke(item) ?? Convert.ToString(item, CultureInfo.CurrentCulture) ?? ""))]);

    private UiCombobox Offer(IOffered items)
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
            ControlId = Id ?? "ui-combobox-" + _instance.ToString(CultureInfo.InvariantCulture), Items = _items, Current = () => _own, Commit = Keep, Many = Multiple == true,
            Clears = ShowClear == true, Locked = Disabled == true, Placeholder = Placeholder, Look = Class,
        });
        return Children is { } written ? picker[written] : picker;
    }
}
