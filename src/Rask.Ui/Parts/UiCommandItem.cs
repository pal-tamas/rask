namespace Rask;

/// <summary>shadcn's <c>CommandItem</c>: one command, found by its words.</summary>
public sealed partial class UiCommandItem : UiBlock
{
    private string? _own;

    /// <summary>The words it is found by, where they are not the ones it shows.</summary>
    public string? Value { get; set; }

    /// <summary>Other words it is found by.</summary>
    public string? Keywords { get; set; }

    /// <summary>Whether it is shown and can't be run.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Whether it is ticked.</summary>
    public bool? Checked { get; set; }

    /// <summary>Runs as it is pressed, or as Enter is while it is lit.</summary>
    public Callback OnClick { get; set; }

    private HTMLDivElement Item(HTMLDivElement row)
    {
        row = row.Id(_own ??= "ui-command-item-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture))
            .Data(Pairs.Of(("rask-match", ((Value ?? UiPickItem.WordsIn(Children)) + " " + Keywords).Trim()), Pairs.When(Disabled == true, "disabled", "true"), Pairs.When(Checked == true, "checked", "true")))
            .Aria(Pairs.Of(Pairs.When(Disabled == true, "disabled", "true")));
        return Disabled != true && OnClick.HasValue ? row.OnClick(OnClick) : row;
    }
}
