namespace Rask;

/// <summary>What the items of a combobox and of a select share: the value a press writes, and the words it is found by.</summary>
public abstract partial class UiPickItem : Component
{
    /// <summary>What the member holds once this is chosen; the words written inside when unset.</summary>
    public object? Value { get; set; }

    /// <summary>Whether choosing it chooses nothing: the first item of a select that may be left empty.</summary>
    public bool? None { get; set; }

    /// <summary>The words it is found and named by, when it draws more than words.</summary>
    public string? Text { get; set; }

    /// <summary>Whether it is shown and can't be chosen.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    private protected abstract string Part { get; }

    /// <summary>The items among <paramref name="parts" />, however deep they are written.</summary>
    internal static IEnumerable<UiPickItem> In(IEnumerable<Component?>? parts)
    {
        foreach (var part in parts ?? [])
        {
            if (part is UiPickItem item)
            {
                yield return item;
            }
            else if (part?.Children is { } inside)
            {
                foreach (var deeper in In(inside))
                {
                    yield return deeper;
                }
            }
        }
    }

    internal PickRow AsRow()
    {
        var words = Text ?? WordsIn(Children).Trim();
        return new PickRow(None == true ? null : Value ?? words, words, null, Disabled == true, this);
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = PickerScope.Of(Part);
        var at = scope.View.Rows.Index().Where(row => ReferenceEquals(row.Item.Written, this)).Select(static row => row.Index).DefaultIfEmpty(-1).First();
        return at < 0
            ? throw new InvalidOperationException($"Ui.{Part} is drawn by a component of its own, where its list can't see it, or beside .Items(…), which draws the rows itself: write it straight in the list.")
            : scope.Picker.Row(scope.View, at, Children, Class);
    }

    // The text written inside, whatever is around it.
    internal static string WordsIn(IEnumerable<Component?>? children) =>
        string.Join(' ', (children ?? []).Select(static child => child is Rask.Core.Components.Text text ? text.Value : WordsIn(child?.Children)).Where(static words => !string.IsNullOrWhiteSpace(words)));
}
