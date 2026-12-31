namespace Rask;

/// <summary>
///     A field of one member, whole: <c>Ui.Field.Bind(() =&gt; order.Name)</c>. The label is the member's <c>[Display]</c> name, the control follows its type.
/// </summary>
/// <remarks>
///     What you write inside takes the place of what it would draw, part by part: <c>Ui.Field.Bind(() =&gt; order.Name)[Ui.Input.Autofocus()]</c> keeps the
///     label and the message. A control written inside has no <c>Bind</c> of its own. An id needs its rows:
///     <c>Ui.Field.Bind(() =&gt; order.Company)[Ui.Combobox.Items(Company.Choices(c =&gt; c.Name))]</c>.
///     A control of your own, an <c>IFormControl&lt;T&gt;</c>, stands there as it is: <c>Ui.Field.Bind(() =&gt; order.Price)[MoneyField]</c>.
///     A day is a field the reader types as they write one, with a calendar beside it, and a range of days a button with a calendar of two months and the usual periods; the browser's own
///     input is <c>[Ui.Input.Type(InputType.Date)]</c>. Money has no input of the browser's: such a control of your own takes it.
/// </remarks>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiField")]
public sealed partial class UiBoundField<T> : UiBlock
{
    /// <summary>The member.</summary>
    public required Expression<Func<T>> Bind { get; set; }

    /// <inheritdoc cref="UiField.Required" />
    public bool? Required { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var bound = ExpressionAccessor.Parse(Bind);
        if (RaskValidation.IsHidden(bound))
        {
            return null;
        }

        Component?[] written = [.. Children ?? []];
        if (FlagsEnum.Is(typeof(T)) && !written.Any(static part => part is IFieldControl or IFormControl or Rask.Core.Forms.UnboundControl))
        {
            return Flags(bound, written);
        }

        var own = written.FirstOrDefault(static part => part is IFieldControl or IFormControl or Rask.Core.Forms.UnboundControl);
        var control = own switch
        {
            null => Drawn(bound),
            Rask.Core.Forms.UnboundControl apps => apps.Over(Bind),
            IFieldControl { Bound: null } kits => kits.Over(Bind),
            _ => own,
        };
        Component label = written.OfType<UiFieldLabel>().FirstOrDefault() ?? Ui.FieldLabel[DisplayNames.Of(Bind) ?? DisplayNames.Words(bound.Field.FieldName)];
        Component? description = written.OfType<UiFieldDescription>().FirstOrDefault()
            ?? (DisplayNames.DescriptionOf(Bind) is { } text ? Ui.FieldDescription[text] : null);
        Component? error = written.OfType<UiFieldError>().FirstOrDefault();
        var rest = written.Where(c => c is not (UiFieldLabel or UiFieldDescription or UiFieldError) && !ReferenceEquals(c, own));

        if (control is not IFieldControl { Beside: true })
        {
            return Said(Ui.Field)[(Component?[])[label, control, .. rest, description, error]];
        }

        return description is null
            ? Said(Ui.Field.Horizontal)[(Component?[])[control, label, .. rest, error]]
            : Said(Ui.Field.Horizontal)[(Component?[])[control, Ui.FieldContent[label, description, error ?? Ui.FieldError], .. rest]];
    }

    private UiField Said(UiField field) => field.Required(Required).Id(Id).Class(Class).Style(Style).Data(Data).Aria(Aria).Attributes(Attributes);

    // Several boxes under one name, as shadcn lays them out: a fieldset, its legend, the help, the boxes and what the form refuses.
    private Component Flags(ExpressionAccessor.Accessor bound, Component?[] written)
    {
        Validator<T>? atLeastOne = FlagsEnum.HasNone(typeof(T)) ? null : new Validator<T>(static value => FlagsEnum.Bits(value) == 0 ? [Rules.Required] : []);
        var boxes = FlagsGroup.Bind(Bind).Validate(atLeastOne);
        var text = DisplayNames.DescriptionOf(Bind);
        var described = written.OfType<UiFieldDescription>().Any() || text is not null;
        IFieldControl group = boxes;
        var scope = new FieldScope(group.ControlId, Bind, locked: false, described);
        scope = Required is { } required ? scope with { Required = required } : scope;
        var rest = written.Where(static c => c is not (UiFieldLegend or UiFieldDescription or UiFieldError));
        return Context.Provide(scope)[
            Ui.FieldSet.Id(Id).Class(Class).Style(Style).Data(Data).Aria(Aria).Attributes(Attributes)[
                written.OfType<UiFieldLegend>().FirstOrDefault() ?? Ui.FieldLegend.Label[DisplayNames.Of(Bind) ?? DisplayNames.Words(bound.Field.FieldName)],
                written.OfType<UiFieldDescription>().FirstOrDefault() ?? (text is null ? null : Ui.FieldDescription[text]),
                boxes,
                rest,
                written.OfType<UiFieldError>().FirstOrDefault() ?? Ui.FieldError
            ]
        ];
    }

    private Component Drawn(ExpressionAccessor.Accessor bound)
    {
        var shape = RaskValidation.ShapeOf(bound);
        var type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return shape?.Kind switch
        {
            FieldKind.Id => throw NoRows(),
            _ when shape?.Kind == FieldKind.Choice || type.IsEnum || Rask.Values.CodeKinds.Is(type) => Ui.Select.Bind(Bind),
            _ when type == typeof(bool) => Ui.Checkbox.Bind(Bind),
            _ when type == typeof(Rask.Values.Upload) => Ui.Input.Bind(Bind),
            _ when type == typeof(DateOnly) => BoundDay.Bind(Bind),
            _ when typeof(Rask.Values.DateRange).IsAssignableFrom(type) => BoundPeriod.Bind(Bind),
            _ when type == typeof(Rask.Values.Money) => throw NoControl("[MoneyField.Bind(…)], a control of your own"),
            _ when ReaderDays.Are(type) || ReaderDays.AreMoments(type) || type == typeof(TimeOnly) => Ui.Input.Bind(Bind),
            _ when string.Equals(shape?.Hint, FieldHints.MultilineText, StringComparison.Ordinal) => Ui.Textarea.Bind(Bind),
            _ when type.IsPrimitive || type == typeof(string) || type == typeof(decimal) || shape?.Kind is FieldKind.Text or FieldKind.Number or FieldKind.Integer => Ui.Input.Bind(Bind),
            _ => throw NoRows(),
        };
    }

    private InvalidOperationException NoControl(string write) =>
        new($"Ui.Field.Bind(() => ….{ExpressionAccessor.Parse(Bind).Field.FieldName}) holds a {typeof(T).Name}, which no one input of the browser's holds: write its control inside, {write}.");

    // At once, by name: an empty box would be found by the reader.
    private InvalidOperationException NoRows() =>
        new($"Ui.Field.Bind(() => ….{ExpressionAccessor.Parse(Bind).Field.FieldName}) holds a {typeof(T).Name}, which is picked from rows: write them inside, "
            + "[Ui.Combobox.Items(Company.Choices(c => c.Name))].");
}
