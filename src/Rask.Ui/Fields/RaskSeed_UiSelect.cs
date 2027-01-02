namespace Rask;

/// <summary>What <c>Ui.Select</c> starts with that no property can hold: rows of any value's type.</summary>
#pragma warning disable CA1707, S101, IDE1006 // the generated seed's name, which this half only extends
public readonly partial struct RaskSeed_UiSelect
#pragma warning restore CA1707, S101, IDE1006
{
    /// <inheritdoc cref="UiSelect.Items{TKey}(IChoiceSource{TKey}, Func{ChoiceRow{TKey}, IEnumerable{Component?}}?)" />
    public UiSelect Items<TKey>(IChoiceSource<TKey> source, Func<ChoiceRow<TKey>, IEnumerable<Component?>>? draw = null) => ((UiSelect)this).Items(source, draw);

    /// <inheritdoc cref="UiSelect.Items{TKey}(IEnumerable{ChoiceRow{TKey}})" />
    public UiSelect Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows) => ((UiSelect)this).Items(rows);

    /// <inheritdoc cref="UiSelect.Items{TKey}(IEnumerable{ChoiceRow{TKey}}, Func{ChoiceRow{TKey}, IEnumerable{Component?}})" />
    public UiSelect Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows, Func<ChoiceRow<TKey>, IEnumerable<Component?>> draw) => ((UiSelect)this).Items(rows, draw);

    /// <inheritdoc cref="UiSelect.Items{TItem}(IEnumerable{TItem}, Func{TItem, string}?, Func{TItem, IEnumerable{Component?}}?)" />
    public UiSelect Items<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text = null, Func<TItem, IEnumerable<Component?>>? draw = null) => ((UiSelect)this).Items(items, text, draw);
}
