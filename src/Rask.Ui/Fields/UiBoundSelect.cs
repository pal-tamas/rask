namespace Rask;

/// <summary>shadcn's <c>Select</c> over a member: an enum or a code offers its own values.</summary>
/// <remarks>A member that may be left empty has a first item that chooses nothing.</remarks>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiSelect")]
public sealed partial class UiBoundSelect<T> : UiBoundPick<T>
{
    private protected override string Called => "Ui.Select";

    /// <inheritdoc cref="UiSelect.Items{TKey}(IChoiceSource{TKey}, Func{ChoiceRow{TKey}, IEnumerable{Component?}}?)" />
    public UiBoundSelect<T> Items<TKey>(IChoiceSource<TKey> source, Func<ChoiceRow<TKey>, IEnumerable<Component?>>? draw = null) => Offer(new AskedRows<TKey>(source, draw));

    /// <inheritdoc cref="UiSelect.Items{TKey}(IEnumerable{ChoiceRow{TKey}})" />
    public UiBoundSelect<T> Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows) => Offer(UiCombobox.Held(rows, null));

    /// <inheritdoc cref="UiSelect.Items{TKey}(IEnumerable{ChoiceRow{TKey}}, Func{ChoiceRow{TKey}, IEnumerable{Component?}})" />
    public UiBoundSelect<T> Items<TKey>(IEnumerable<ChoiceRow<TKey>> rows, Func<ChoiceRow<TKey>, IEnumerable<Component?>> draw) => Offer(UiCombobox.Held(rows, draw));

    /// <inheritdoc cref="UiSelect.Items{TItem}(IEnumerable{TItem}, Func{TItem, string}?, Func{TItem, IEnumerable{Component?}}?)" />
    public UiBoundSelect<T> Items<TItem>(IEnumerable<TItem> items, Func<TItem, string>? text = null, Func<TItem, IEnumerable<Component?>>? draw = null) => Offer(UiCombobox.Held(items, text, draw));

    internal UiBoundSelect<T> Offer(IOffered? items)
    {
        Take(items);
        return this;
    }

    private string Prompt => Placeholder ?? RaskStrings.Get(RaskString.SelectChoose, "Choose...");

    // The rows handed over, or the member's own values; before them the one that chooses nothing, where nothing is an answer.
    private IOffered Rows()
    {
        var chooseNone = !Several && Answers.MayBeNone(typeof(T), Bind);
        if (Offered is { Whole: null } asked)
        {
            return chooseNone ? new RowsAfterNone(asked, new PickRow(null, Prompt)) : asked;
        }

        var rows = Offered?.Whole ?? [.. OwnValues.Of(Bind, typeof(T), Answers.In(Current(), Several)).Select(static option => new PickRow(option.Value, option.Label))];
        if (Offered is null && rows.Count == 0)
        {
            throw new InvalidOperationException("Ui.Select has no rows to pick from, and its member no values of its own: write .Items(years), or its items inside.");
        }

        return new HeldRows<T>(chooseNone ? [new PickRow(null, Prompt), .. rows] : rows);
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var picker = Picker.Ask(Asking(Children is null || Offered is not null ? Rows() : null) with { Select = true, Own = !IsHeard && !Several, Placeholder = Prompt });
        return Children is { } written ? picker[written] : picker;
    }
}
