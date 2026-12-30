using Rask.Core.Virtualization;

namespace Rask;

/// <summary>shadcn's <c>Combobox</c> over a member that holds a row's id, or several.</summary>
/// <remarks>
///     A member that is a collection takes several answers, each a chip: <c>Ui.Combobox.Bind(() =&gt; r.Products).Items(Product.Choices(p =&gt; p.Name))</c>.
///     Rows of a read face are searched and paged where they are kept, and what is chosen stays named when no search brings its row, or its row was archived.
/// </remarks>
/// <typeparam name="T">The member's type: the id, the id or nothing, or a collection of ids.</typeparam>
[RaskChainEntry("UiCombobox")]
public sealed partial class UiBoundCombobox<T> : UiBoundPick<T>
{
    private protected override string Called => "Ui.Combobox";

    /// <inheritdoc cref="UiCombobox.ShowClear" />
    public bool? ShowClear { get; set; }

    /// <inheritdoc cref="UiCombobox.Items{TKey}(IChoiceSource{TKey}, Func{ChoiceRow{TKey}, IEnumerable{Component?}}?)" />
    public UiBoundCombobox<T> Items<TKey>(IChoiceSource<TKey> source, Func<ChoiceRow<TKey>, IEnumerable<Component?>>? draw = null) => Offer(new AskedRows<TKey>(source, draw));

    /// <inheritdoc cref="UiCombobox.Items{TKey}(IEnumerable{ChoiceRow{TKey}})" />
    public UiBoundCombobox<T> Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows) => Offer(UiCombobox.Held(rows, null));

    /// <inheritdoc cref="UiCombobox.Items{TKey}(IEnumerable{ChoiceRow{TKey}}, Func{ChoiceRow{TKey}, IEnumerable{Component?}})" />
    public UiBoundCombobox<T> Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows, Func<ChoiceRow<TKey>, IEnumerable<Component?>> draw) => Offer(UiCombobox.Held(rows, draw));

    /// <inheritdoc cref="UiCombobox.Items{TItem}(IEnumerable{TItem}, Func{TItem, string}?, Func{TItem, IEnumerable{Component?}}?)" />
    public UiBoundCombobox<T> Items<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text = null, Func<TItem, IEnumerable<Component?>>? draw = null) => Offer(UiCombobox.Held(items, text, draw));

    internal UiBoundCombobox<T> Offer(IOffered? items)
    {
        Take(items);
        return this;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (Offered is null && Children is null && Several)
        {
            throw NoRows();
        }

        if (Offered is null && Children is null)
        {
            throw new InvalidOperationException("Ui.Combobox has no rows to pick from: write .Items(Company.Choices(c => c.Name)), or its items inside.");
        }

        var picker = Picker.Ask(Asking(Offered) with { Clears = ShowClear ?? Answers.MayBeNone(typeof(T), Bind) });
        return Children is { } written ? picker[written] : picker;
    }
}
