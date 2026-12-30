namespace Rask.Shadcn;

/// <summary>shadcn's <c>RadioGroup</c> over a member, or a value the page keeps. With no items written, an enum or a code offers its own.</summary>
/// <typeparam name="T">The type of an item's value.</typeparam>
[RaskChainEntry("UiRadioGroup")]
public sealed partial class UiBoundRadioGroup<T> : UiBound<T>
{
    private string? _own;

    /// <summary>Its <c>aria-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Aria { get; set; }

    /// <summary>Its <c>data-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var id = Bind is null ? Id : ControlId;
        var name = id ?? (_own ??= "ui-radio-" + UiInstanceCounter.Next().ToString(CultureInfo.InvariantCulture));
        var names = Names();
        var scope = new RadioScope(name, Current(), IsLocked, names.ContainsKey("invalid"), value => Commit((T)value!));
        return Div.Id(id).Role("radiogroup").Class(Look.RadioGroup, Class).Data(Pairs.With(Data, ("slot", "radio-group"))).Aria(Pairs.With(Aria, [.. names.Select(static n => (n.Key, n.Value))]))[
            Context.Provide(scope)[Children ?? Own(name)]
        ];
    }

    private IEnumerable<Component?> Own(string name) =>
        ((Bind is { } bind ? RaskValidation.ShapeOf(ExpressionAccessor.Parse(bind))?.Options : null) ?? EnumOptions.Of(Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T)))
            .Select((option, i) => (Component)Ui.Field.Horizontal.Key(option.Label)[
                Ui.RadioGroupItem.Value(option.Value).Id(name + "-" + i.ToString(CultureInfo.InvariantCulture)),
                Ui.FieldLabel.For(name + "-" + i.ToString(CultureInfo.InvariantCulture)).Class("font-normal")[option.Label]
            ]);
}
