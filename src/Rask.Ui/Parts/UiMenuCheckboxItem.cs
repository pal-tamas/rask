namespace Rask;

/// <summary>A row that is on or off. The menu stays open.</summary>
public abstract partial class UiMenuCheckboxItem : UiMenuChoice
{
    /// <summary>Whether it is on.</summary>
    public bool? Checked { get; set; }

    /// <summary>The member that says whether it is on.</summary>
    public Expression<Func<bool>>? Bind { get; set; }

    /// <summary>Runs with whether it is on, once that changed.</summary>
    public Callback<bool> OnCheckedChange { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private protected override bool IsChecked => Bind is { } bind ? (bool)ExpressionAccessor.Parse(bind).Getter()! : Checked == true;

    private protected override string? PartRole => "menuitemcheckbox";

    private protected override Func<Task> Chosen => Turn;

    private async Task Turn()
    {
        var on = !IsChecked;
        if (Bind is { } bind)
        {
            ExpressionAccessor.Parse(bind).Setter(on);
        }

        await OnCheckedChange.Invoke(on);
    }
}
