namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Select</c>: one of a few. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</para>
///     <para><b>Usage</b></para>
///     <para>
///         An enum or a code offers its own values. Other rows are handed to <c>Items</c>, or written: <c>Ui.SelectTrigger</c> with a <c>Ui.SelectValue</c>, and
///         <c>Ui.SelectContent</c> with a <c>Ui.SelectItem</c> for each. For rows of a table, found by typing, there is <c>Ui.Combobox</c>.
///     </para>
///     <para><b>Uncontrolled</b></para>
///     <para>
///         With nothing bound and no <c>OnChange</c> the browser keeps what is picked, and the page is sent nothing: <c>Ui.Select.Value("usd").Name("currency")</c>
///         has a default, and a form reads the pick by its name. A radio group, a checkbox and a switch are the same.
///     </para>
///     <para><b>When it is written</b></para>
///     <para>What is picked is in the member at once, where what is typed, ticked or dated waits for the next action: fields that depend on it are there with the pick.</para>
///     <para><b>Invalid</b></para>
///     <para>In a bound field nothing is written for this: what the form refuses is drawn so, with its message, and assistive tech hears it. <c>Ui.Field.Data(("invalid", "true"))</c> and <c>.Aria(("invalid", "true"))</c> say it by hand.</para>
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

    /// <summary>Whether it takes several answers, held and posted in the order they were picked. Bound to a member, a collection does.</summary>
    public bool? Multiple { get; set; }

    /// <summary>The name its answer is posted under by a plain HTML form, a field for each of several.</summary>
    public string? Name { get; set; }

    /// <summary>Its id.</summary>
    public string? Id { get; set; }

    /// <summary>Classes for its button.</summary>
    public string? Class { get; set; }

    /// <summary>Its <c>data-*</c>, on what the keyboard meets.</summary>
    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    /// <summary>Its <c>aria-*</c>: a name where no field around it gives one.</summary>
    public IReadOnlyDictionary<string, string?>? Aria { get; set; }

    /// <summary>Any other attribute of it: <c>.Attributes(("title", "Said on hover"))</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Attributes { get; set; }

    /// <summary>The rows of a read face, or the values its rows hold, asked for a page at a time and named in the reader's language: <c>Invoice.Select(i =&gt; i.Country).Distinct().Choices()</c>. What is chosen stays named when no row holds it any more.</summary>
    /// <remarks>A select is not searched: many rows belong in a <c>Ui.Combobox</c>, which takes the same.</remarks>
    /// <param name="source">What answers a page.</param>
    /// <param name="draw">What a row shows in place of its words, one line high in a long list: <c>c =&gt; [Lucide.Building, c.Text]</c>.</param>
    /// <typeparam name="TKey">The type of a row's value.</typeparam>
    public UiSelect Items<TKey>(IChoiceSource<TKey> source, Func<ChoiceRow<TKey>, IEnumerable<Component?>>? draw = null) => Offer(new AskedRows<TKey>(source, draw));

    /// <summary>The rows, all here. Of a list the page holds: <c>categories.Select(c =&gt; new ChoiceRow&lt;CategoryId&gt;(c.Id, $"{c.Code} {c.Name}"))</c>.</summary>
    /// <param name="rows">Each row's value and words.</param>
    /// <typeparam name="TKey">The type of a row's value.</typeparam>
    public UiSelect Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows) => Offer(UiCombobox.Held(rows, null));

    /// <summary>The rows, each as the app draws it.</summary>
    /// <param name="rows">Each row's value and words.</param>
    /// <param name="draw">What a row shows in place of its words, one line high in a long list: <c>c =&gt; [Lucide.Building, c.Text]</c>.</param>
    /// <typeparam name="TKey">The type of a row's value.</typeparam>
    public UiSelect Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows, Func<ChoiceRow<TKey>, IEnumerable<Component?>> draw) => Offer(UiCombobox.Held(rows, draw));

    /// <summary>The values themselves.</summary>
    /// <param name="items">The values a pick writes.</param>
    /// <param name="text">What each is called; its own text when unset.</param>
    /// <param name="draw">What a row shows in place of its words, one line high in a long list: <c>c =&gt; [Lucide.Building, c.Text]</c>.</param>
    /// <typeparam name="TItem">The type of a value.</typeparam>
    public UiSelect Items<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text = null, Func<TItem, IEnumerable<Component?>>? draw = null) => Offer(UiCombobox.Held(items, text, draw));

    string IFieldControl.ControlId => "";

    LambdaExpression? IFieldControl.Bound => null;

    bool IFieldControl.Locked => Disabled == true;

    Component IFieldControl.Over<T>(Expression<Func<T>> bind)
    {
        var bound = Ui.Select.Bind(bind).Placeholder(Placeholder).Disabled(Disabled).Id(Id).Name(Name).Class(Class).Data(Data).Aria(Aria).Attributes(Attributes).Offer(_items);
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
            ControlId = Id ?? "ui-select-" + _instance.ToString(CultureInfo.InvariantCulture),
            Items = _items,
            Current = () => _own,
            Commit = Keep,
            Many = Multiple == true,
            Locked = Disabled == true,
            Select = true,
            Own = Multiple != true,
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
