namespace Rask;

/// <summary>What <c>Ui.Combobox</c> starts with that no property can hold: rows of any value's type.</summary>
#pragma warning disable CA1707, S101, IDE1006 // the generated seed's name, which this half only extends
public readonly partial struct RaskSeed_UiCombobox
#pragma warning restore CA1707, S101, IDE1006
{
    /// <inheritdoc cref="UiCombobox.Items{TKey}(IChoiceSource{TKey})" />
    public UiCombobox Items<TKey>(IChoiceSource<TKey> source) => ((UiCombobox)this).Items(source);

    /// <inheritdoc cref="UiCombobox.Items{TKey}(IEnumerable{ChoiceRow{TKey}})" />
    public UiCombobox Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows) => ((UiCombobox)this).Items(rows);

    /// <inheritdoc cref="UiCombobox.Items{TItem}(IEnumerable{TItem}, Func{TItem, string}?)" />
    public UiCombobox Items<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text = null) => ((UiCombobox)this).Items(items, text);
}
