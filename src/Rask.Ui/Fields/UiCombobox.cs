using Rask.Core.Virtualization;

namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Combobox</c>: one row of many, found by typing. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</para>
///     <para><b>Usage</b></para>
///     <para>
///         Its rows are handed to <c>Items</c>, and its parts are drawn by itself. Written parts take their place: <c>Ui.ComboboxInput</c>,
///         <c>Ui.ComboboxContent</c> with <c>Ui.ComboboxEmpty</c> and <c>Ui.ComboboxList</c>, and in that a <c>Ui.ComboboxItem</c> for each row drawn otherwise than as words.
///     </para>
///     <para><b>When it is written</b></para>
///     <para>What is picked is in the member at once, where what is typed, ticked or dated waits for the next action: fields that depend on it are there with the pick.</para>
///     <para><b>Invalid</b></para>
///     <para>In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. <c>Ui.Field.Data(("invalid", "true"))</c> and <c>.Aria(("invalid", "true"))</c> say it by hand.</para>
///     <para><b>Auto Highlight</b></para>
///     <para>The first row found is lit as the reader types, and Enter picks it.</para>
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

    /// <summary>Whether it takes several answers, held and posted in the order they were picked. Bound to a member, a collection does.</summary>
    public bool? Multiple { get; set; }

    /// <summary>The name its answer is posted under by a plain HTML form, a field for each of several.</summary>
    public string? Name { get; set; }

    /// <summary>Its id.</summary>
    public string? Id { get; set; }

    /// <summary>Classes for its box.</summary>
    public string? Class { get; set; }

    /// <summary>Its <c>data-*</c>, on what the keyboard meets.</summary>
    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    /// <summary>Its <c>aria-*</c>: a name where no field around it gives one.</summary>
    public IReadOnlyDictionary<string, string?>? Aria { get; set; }

    /// <summary>Any other attribute of it: <c>.Attributes(("title", "Said on hover"))</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Attributes { get; set; }

    /// <summary>The rows, searched and paged where they are kept: <c>Company.Choices(c =&gt; c.Name)</c>.</summary>
    /// <param name="source">Where the rows come from.</param>
    /// <param name="draw">What a row shows in place of its words, one line high in a long list: <c>c =&gt; [Lucide.Building, c.Text]</c>.</param>
    /// <typeparam name="TKey">The type of a row's id.</typeparam>
    public UiCombobox Items<TKey>(IChoiceSource<TKey> source, Func<ChoiceRow<TKey>, IEnumerable<Component?>>? draw = null) => Offer(new AskedRows<TKey>(source, draw));

    /// <summary>The rows, all here: the browser narrows them as the reader types. Of a list the page holds: <c>categories.Select(c =&gt; new ChoiceRow&lt;CategoryId&gt;(c.Id, $"{c.Code} {c.Name}"))</c>.</summary>
    /// <param name="rows">Each row's id and words.</param>
    /// <typeparam name="TKey">The type of a row's id.</typeparam>
    public UiCombobox Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows) => Offer(Held(rows, null));

    /// <summary>The rows, each as the app draws it: the browser narrows them as the reader types.</summary>
    /// <param name="rows">Each row's id and words.</param>
    /// <param name="draw">What a row shows in place of its words, one line high in a long list: <c>c =&gt; [Lucide.Building, c.Text]</c>.</param>
    /// <typeparam name="TKey">The type of a row's id.</typeparam>
    public UiCombobox Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows, Func<ChoiceRow<TKey>, IEnumerable<Component?>> draw) => Offer(Held(rows, draw));

    /// <summary>The values themselves, all here.</summary>
    /// <param name="items">The values a pick writes.</param>
    /// <param name="text">What each is called; its own text when unset.</param>
    /// <param name="draw">What a row shows in place of its words, one line high in a long list: <c>c =&gt; [Lucide.Building, c.Text]</c>.</param>
    /// <typeparam name="TItem">The type of a value.</typeparam>
    public UiCombobox Items<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text = null, Func<TItem, IEnumerable<Component?>>? draw = null) => Offer(Held(items, text, draw));

    string IFieldControl.ControlId => "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind)
    {
        var bound = Ui.Combobox.Bind(bind).Placeholder(Placeholder).Disabled(Disabled).ShowClear(ShowClear).Id(Id).Name(Name).Class(Class).Data(Data).Aria(Aria).Attributes(Attributes).Offer(_items);
        return Children is { } written ? bound[written] : bound;
    }

    internal static HeldRows<TKey> Held<TKey>(IEnumerable<ChoiceRow<TKey>> rows, Func<ChoiceRow<TKey>, IEnumerable<Component?>>? draw) =>
        new([.. rows.Select(row => new PickRow(row.Id, row.Text, row.Detail, Draw: draw is null ? null : () => draw(row)))]);

    internal static HeldRows<TItem> Held<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text, Func<TItem, IEnumerable<Component?>>? draw) =>
        new([.. items.Select(item => new PickRow(item, text?.Invoke(item) ?? Convert.ToString(item, CultureInfo.CurrentCulture) ?? "", Draw: draw is null ? null : () => draw(item)))]);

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
            ControlId = Id ?? "ui-combobox-" + _instance.ToString(CultureInfo.InvariantCulture),
            Items = _items,
            Current = () => _own,
            Commit = Keep,
            Many = Multiple == true,
            Clears = ShowClear == true,
            Locked = Disabled == true,
            Placeholder = Placeholder,
            Look = Class,
            Names = Aria,
            Marks = Data,
            Attributes = Attributes,
            Posts = Name,
        });
        return Children is { } written ? picker[written] : picker;
    }
}
