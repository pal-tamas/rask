namespace Rask;

/// <summary>shadcn's <c>ToggleGroup</c> over a member: a value, or an array or list of them. With no items written, an enum or a code offers its own.</summary>
/// <remarks>The pressed item pressed again lets go where the member may be left empty; where it may not, it stays.</remarks>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiToggleGroup")]
public sealed partial class UiBoundToggleGroup<T> : UiBound<T>
{
    /// <summary>Its items' colours.</summary>
    public Ui.ToggleVariant? Variant { get; set; }

    /// <summary>How tall its items are.</summary>
    public Ui.ToggleSize? Size { get; set; }

    /// <summary>The room between its items, in quarters of a rem; 2 when unset. At 0 they stand as one piece.</summary>
    public int? Spacing { get; set; }

    /// <summary>Whether its items stand beside each other or under each other.</summary>
    public Ui.ToggleGroupOrientation? Orientation { get; set; }

    private T? _own;
    private bool _kept;

    private static bool Several { get; } = Answers.Several(typeof(T));

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = new ToggleGroupScope(Variant, Size, Spacing ?? 2, IsLocked, Answers.In(_kept ? _own : Current(), Several), Press);
        var row = ToggleGroupScope.Row(Orientation is Ui.ToggleGroupOrientation.Vertical, Several).Id(Bind is null ? Id : ControlId).Aria(Names());
        return UiToggleGroup.Drawn(Said(row), Class, Variant, Size, Spacing, Orientation, [Context.Provide(scope)[Children ?? Own()]]);
    }

    private IEnumerable<Component?> Own() =>
        ((Bind is { } bind ? RaskValidation.ShapeOf(ExpressionAccessor.Parse(bind))?.Options : null) ?? EnumOptions.Of(Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T)))
            .Select(static option => Ui.ToggleGroupItem.Key(option.Label).Value(option.Value)[option.Label]);

    private Task Press(object? value)
    {
        var pressed = ToggleGroupScope.After(Answers.In(_kept ? _own : Current(), Several), value, Several);
        if (IsLocked || (pressed.Length == 0 && !Several && !Answers.MayBeNone(typeof(T), Bind)))
        {
            return Task.CompletedTask;
        }

        return Take((Several, pressed) switch
        {
            (true, _) => (T)Answers.Of(typeof(T), pressed),
            (_, [{ } only, ..]) => (T)only,
            _ => default!,
        });
    }

    // Nobody else keeps it: neither a member nor the page.
    private Task Take(T value)
    {
        if (Bind is not null || OnChange.HasValue)
        {
            return Commit(value);
        }

        (_own, _kept) = (value, true);
        return Task.CompletedTask;
    }
}
