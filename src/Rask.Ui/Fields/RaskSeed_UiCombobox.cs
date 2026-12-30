using Rask.Core.Virtualization;

namespace Rask;

/// <summary>The one step of a combobox no property can hold: rows of any id's type.</summary>
#pragma warning disable CA1707, S101, IDE1006 // the generated seed's name, which this half only extends
public readonly partial struct RaskSeed_UiCombobox
#pragma warning restore CA1707, S101, IDE1006
{
    /// <inheritdoc cref="UiCombobox.Items{TKey}(IChoiceSource{TKey})" />
    public UiCombobox Items<TKey>(IChoiceSource<TKey> source) => ((UiCombobox)this).Items(source);
}
