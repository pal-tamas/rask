namespace Rask;

/// <summary>shadcn's <c>Field</c>: a control with its label, its help and its error.</summary>
/// <remarks>
///     <para>
///         Around a bound control the field does the rest: the label names it and carries the required mark, the form's refusal stands under it, and
///         a field that is refused, disabled or not this reader's to change is drawn so. A part you write is the one that is drawn.
///     </para>
///     <para><b>Validation and Errors</b></para>
///     <para>Around a bound control the field marks itself and its control, and shows what the form refuses: nothing of it is written.</para>
/// </remarks>
public sealed partial class UiField : Component
{
    /// <summary>Label over the control when unset; <c>.Horizontal</c> beside it.</summary>
    public Ui.FieldOrientation? Orientation { get; set; }

    /// <summary>Its id.</summary>
    public string? Id { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <summary>Its <c>data-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        Component?[] written = [.. Children ?? []];
        Component?[] all = [.. written.SelectMany(static c => c is UiFieldContent ? [c, .. c.Children ?? []] : new[] { c })];
        var scope = all.OfType<IFieldControl>().FirstOrDefault(static c => c.Bound is not null) is { } control
            ? FieldScope.From(control, all.Any(static c => c is UiFieldDescription))
            : null;
        var (name, look) = Orientation switch
        {
            Ui.FieldOrientation.Horizontal => ("horizontal", UiLook.FieldOrientationHorizontal),
            Ui.FieldOrientation.Responsive => ("responsive", UiLook.FieldOrientationResponsive),
            _ => ("vertical", UiLook.FieldOrientationVertical),
        };
        var box = Div.Id(Id).Role("group").Class(UiLook.Field, look, Class).Data(Pairs.With(
            Data, ("slot", "field"), ("orientation", name), Pairs.When(scope?.Invalid == true, "invalid", "true"), Pairs.When(scope?.Locked == true, "disabled", "true")));
        if (scope is null)
        {
            return box[written];
        }

        return box[Context.Provide(scope)[all.Any(static c => c is UiFieldError) ? written : [.. written, Ui.FieldError]]];
    }
}
