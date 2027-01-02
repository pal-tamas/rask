namespace Rask;

/// <summary>One of the group's rows.</summary>
public abstract partial class UiMenuRadioItem : UiMenuChoice
{
    private MenuRadioScope? _group;

    /// <summary>What the group's <c>Value</c> is when it is chosen.</summary>
    public string? Value { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private protected override bool IsChecked => Value is not null && string.Equals(MenuRadioScope.Here?.Chosen, Value, StringComparison.Ordinal);

    private protected override string? PartRole => "menuitemradio";

    private protected override Func<Task> Chosen => () => _group?.Choose(Value ?? "") ?? Task.CompletedTask;

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        _group = MenuRadioScope.Here;
        base.Say(data, aria);
    }
}
