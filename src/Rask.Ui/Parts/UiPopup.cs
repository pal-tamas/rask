namespace Rask;

/// <summary>What a popover and a menu share: a trigger, and a panel the browser opens beside it.</summary>
public abstract partial class UiPopup : Component
{
    private string? _own;

    private protected abstract string Kind { get; }

    private protected virtual PopupScope Scope(string id) => new(id);

    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = Scope(_own ??= "ui-popup-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture));
        Component?[] children = [.. Children ?? []];
        if (children.OfType<UiOverlayTrigger>().FirstOrDefault() is { } trigger)
        {
            trigger.Opens(("popovertarget", scope.Id), ("aria-haspopup", Kind), ("aria-expanded", "false"));
            trigger.Anchors(scope.Id);
        }

        return Context.Provide(scope)[children];
    }
}
