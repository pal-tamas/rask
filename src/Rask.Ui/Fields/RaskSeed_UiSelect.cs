namespace Rask;

/// <summary>What <c>Ui.Select</c> starts with that no property can hold: rows of any value's type.</summary>
#pragma warning disable CA1707, S101, IDE1006 // the generated seed's name, which this half only extends
public readonly partial struct RaskSeed_UiSelect
#pragma warning restore CA1707, S101, IDE1006
{
    /// <inheritdoc cref="UiSelect.Items{TKey}(IEnumerable{ChoiceRow{TKey}})" />
    public UiSelect Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows) => ((UiSelect)this).Items(rows);

    /// <inheritdoc cref="UiSelect.Items{TItem}(IEnumerable{TItem}, Func{TItem, string}?)" />
    public UiSelect Items<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text = null) => ((UiSelect)this).Items(items, text);
}
