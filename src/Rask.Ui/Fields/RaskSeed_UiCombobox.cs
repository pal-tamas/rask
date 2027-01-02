namespace Rask;

/// <summary>What <c>Ui.Combobox</c> starts with that no property can hold: rows of any value's type.</summary>
#pragma warning disable CA1707, S101, IDE1006 // the generated seed's name, which this half only extends
public readonly partial struct RaskSeed_UiCombobox
#pragma warning restore CA1707, S101, IDE1006
{
    /// <inheritdoc cref="UiCombobox.Items{TKey}(IChoiceSource{TKey}, Func{ChoiceRow{TKey}, IEnumerable{Component?}}?)" />
    public UiCombobox Items<TKey>(IChoiceSource<TKey> source, Func<ChoiceRow<TKey>, IEnumerable<Component?>>? draw = null) => ((UiCombobox)this).Items(source, draw);

    /// <inheritdoc cref="UiCombobox.Items{TKey}(IEnumerable{ChoiceRow{TKey}})" />
    public UiCombobox Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows) => ((UiCombobox)this).Items(rows);

    /// <inheritdoc cref="UiCombobox.Items{TKey}(IEnumerable{ChoiceRow{TKey}}, Func{ChoiceRow{TKey}, IEnumerable{Component?}})" />
    public UiCombobox Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows, Func<ChoiceRow<TKey>, IEnumerable<Component?>> draw) => ((UiCombobox)this).Items(rows, draw);

    /// <inheritdoc cref="UiCombobox.Items{TItem}(IEnumerable{TItem}, Func{TItem, string}?, Func{TItem, IEnumerable{Component?}}?)" />
    public UiCombobox Items<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text = null, Func<TItem, IEnumerable<Component?>>? draw = null) => ((UiCombobox)this).Items(items, text, draw);
}
