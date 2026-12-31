namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Drawer</c>: a panel from the edge of the screen, which a swipe puts away.</para>
///     <para>A drawer inside another one stands in front of it, and the one behind is seen to step back.</para>
/// </remarks>
public sealed partial class UiDrawer : UiModal
{
    /// <summary>The swipe that puts it away, and so the side it stands on. <c>Down</c>, at the foot of the screen, when unset.</summary>
    public Ui.SwipeDirection? SwipeDirection { get; set; }

    /// <summary>Whether it shows the bar it is taken by.</summary>
    public bool? ShowSwipeHandle { get; set; }

    /// <summary>The heights it comes to rest at, for one that is swiped up and down: <c>.SnapPoints(["31rem", 1])</c>. It opens at the first.</summary>
    public IReadOnlyList<Ui.SnapPoint>? SnapPoints { get; set; }

    /// <summary>The height it rests at, where the page says it; with <see cref="OnSnapPointChange" />, which says where the reader left it.</summary>
    public Ui.SnapPoint? SnapPoint { get; set; }

    /// <summary>Runs when the reader has moved it to another of its heights.</summary>
    public Callback<Ui.SnapPoint> OnSnapPointChange { get; set; }

    /// <summary>Whether a swipe goes to the next height and no further, however fast.</summary>
    public bool? SnapToSequentialPoints { get; set; }

    /// <summary>Whether the page behind it waits until it is closed. <c>true</c> when unset; with <c>false</c> the page stays in use.</summary>
    public bool? Modal { get; set; }

    /// <summary>Whether a press outside it leaves it open.</summary>
    public bool? DisablePointerDismissal { get; set; }

    private protected override bool IsModal => Modal != false;

    private protected override bool IsContent(Component? child) => child is UiDrawerContent;

    private protected override Component Content(IEnumerable<Component?> children) => Ui.DrawerContent[children];

    private bool HasSnapPoints => SnapPoints is { Count: > 0 };

    private protected override (string, string?)[] Marks =>
    [
        ("rask-drawer", UiDrawerContent.Name(SwipeDirection ?? Ui.SwipeDirection.Down)),
        Pairs.When(DisablePointerDismissal == true, "rask-drawer-stays", ""),
        Pairs.When(HasSnapPoints, "rask-drawer-snaps", string.Join(' ', SnapPoints ?? [])),
        Pairs.When(SnapPoint is not null, "rask-drawer-snap", SnapPoint?.ToString()),
        Pairs.When(SnapToSequentialPoints == true, "rask-drawer-sequential", ""),
    ];

    private protected override Component? Beside => HasSnapPoints && OnSnapPointChange.HasValue
        ? Input.Value(string.Empty).Type(InputType.Hidden).Data(("rask-drawer-snapped", ""), ("rask-unguarded", "")).OnChange(new Callback<string>(Rested))
        : null;

    // One of the page's own heights, whatever a browser sends.
    private async Task Rested(string said)
    {
        foreach (var height in (SnapPoints ?? []).Where(point => string.Equals(point.ToString(), said, StringComparison.Ordinal)).Take(1))
        {
            await OnSnapPointChange.Invoke(height);
        }
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        Context.Provide(new DrawerScope(SwipeDirection ?? Ui.SwipeDirection.Down, ShowSwipeHandle == true, HasSnapPoints, IsModal))[base.Render()];
}
