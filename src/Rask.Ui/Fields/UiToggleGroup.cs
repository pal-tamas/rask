namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>ToggleGroup</c>: toggles of which one is pressed, or with <c>Multiple</c> several. Inside <c>Ui.Field.Bind(…)</c> it takes the field's member.</para>
/// </remarks>
public sealed partial class UiToggleGroup : UiPlain
{
    private IReadOnlyList<object?>? _own;
    private string[] _first = [];

    /// <summary>Its items' colours.</summary>
    public Ui.ToggleVariant? Variant { get; set; }

    /// <summary>How tall its items are.</summary>
    public Ui.ToggleSize? Size { get; set; }

    /// <summary>The room between its items, in quarters of a rem; 2 when unset. At 0 they stand as one piece.</summary>
    public int? Spacing { get; set; }

    /// <summary>Whether its items stand beside each other or under each other.</summary>
    public Ui.ToggleGroupOrientation? Orientation { get; set; }

    /// <summary>Whether several may be pressed. Bound to a member, a collection does.</summary>
    public bool? Multiple { get; set; }

    /// <summary>The items pressed at first, by their <c>Value</c>.</summary>
    /// <param name="pressed">The items' values.</param>
    public UiToggleGroup Value(params string[] pressed)
    {
        _first = pressed;
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    private protected override Component Over<T>(Expression<Func<T>> bind)
    {
        UiBoundToggleGroup<T> over = Ui.ToggleGroup.Bind(bind).Id(Id).Class(Class).Data(Data).Aria(Aria).Attributes(Attributes).Disabled(Disabled).Variant(Variant).Size(Size).Spacing(Spacing).Orientation(Orientation);
        return Children is null ? over : over[Children];
    }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var pressed = _own ?? _first;
        var scope = new ToggleGroupScope(Variant, Size, Spacing ?? 2, Disabled == true, pressed, Press);
        var row = ToggleGroupScope.Row(Orientation is Ui.ToggleGroupOrientation.Vertical, Multiple == true);
        return Drawn(row.Id(Id).Aria(Aria).Attributes(Attributes).Data(Pairs.With(Data, [.. row.Data!.Select(static d => (d.Key, d.Value))])), Class, Variant, Size, Spacing, Orientation, [Context.Provide(scope)[Children ?? []]]);
    }

    private Task Press(object? value)
    {
        _own = ToggleGroupScope.After(_own ?? _first, value, Multiple == true);
        return Task.CompletedTask;
    }
}
