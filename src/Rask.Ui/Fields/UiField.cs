namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Field</c>: a control with its label, its help and its error.</para>
///     <para><b>Usage</b></para>
///     <para>
///         Around a bound control the field does the rest: the label names it and carries the required mark, the form's refusal stands under it, and
///         a field that is refused, disabled or not this reader's to change is drawn so. A part you write is the one that is drawn.
///     </para>
///     <para><b>Validation and Errors</b></para>
///     <para>Around a bound control the field marks itself and its control, and shows what the form refuses: nothing of it is written.</para>
/// </remarks>
public sealed partial class UiField : UiBlock
{
    /// <summary>
    ///     Whether the member has to be filled, for one the form asks for only sometimes: <c>.Required(order.Express)</c>. The label is marked, and assistive tech
    ///     hears it from the control, whichever stands here. Unset, the member's own rules say it. It refuses nothing: the rule itself does.
    /// </summary>
    public bool? Required { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    // Found once for a render: by Root, which is asked first.
    private FieldScope? _scope;

    private HTMLDivElement Root(HTMLDivElement box)
    {
        var parts = Parts().ToList();
        var described = parts.Exists(static c => c is UiFieldDescription);
        _scope = parts.OfType<IFieldControl>().FirstOrDefault(static c => c.Bound is not null) is { } control
            ? new FieldScope(control.ControlId, control.Bound!, control.Locked, described)
            : FieldScope.Around(parts, described);
        if (Required is { } required && _scope is not null)
        {
            _scope = _scope with { Required = required };
        }

        return box.Data(Pairs.Of(Pairs.When(_scope?.Invalid == true, "invalid", "true"), Pairs.When(_scope?.Locked == true, "disabled", "true")));
    }

    private IEnumerable<Component?> Inside(IEnumerable<Component?> children) =>
        _scope is null || Parts().Any(static c => c is UiFieldError) ? children : [.. children, Ui.FieldError];

    private Component Scoped(Component drawn) => _scope is null ? drawn : Context.Provide(_scope)[drawn];

    private IEnumerable<Component?> Parts() => (Children ?? []).SelectMany(static c => c is UiFieldContent ? [c, .. c.Children ?? []] : new[] { c });
}
